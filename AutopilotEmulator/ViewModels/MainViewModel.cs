using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using AutopilotEmulator.Models;
using AutopilotEmulator.N2K;
using AutopilotEmulator.Pcan;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AutopilotEmulator.ViewModels;

public partial class MainViewModel : ObservableObject, IDisposable
{
    private static readonly ushort[] SupportedVesselHullTypes =
    [
        0x5200, 0x5201, 0x5202, 0x5203,
        0x5204, 0x5205, 0x5206, 0x5207,
        0x5208, 0x5209, 0x520A, 0x520B
    ];

    private static readonly ushort[] RootPilotMenus =
    [
        0x2800, 0x2801, 0x2802, 0x2803, 0x2804,
        0x2805, 0x2806, 0x2807, 0x2808
    ];

    private static readonly ushort[] Menu2801Items =
    [
        0x5010, 0x5011, 0x5016, 0x5023, 0x5026, 0x5027
    ];

    private static readonly string PacketLogPath =
        Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "packets.log");

    private static readonly HashSet<uint> LoggedPgns =
    [
        N2KHelpers.PGN_GROUP_FUNCTION,
        N2KHelpers.PGN_PILOT_CONFIGURATION,
        N2KHelpers.PGN_PILOT_WIND_DATUM,
        N2KHelpers.PGN_PILOT_MODE_STATUS,
        N2KHelpers.PGN_PILOT_HEADING,
        N2KHelpers.PGN_PILOT_LOCKED_HEADING,
        N2KHelpers.PGN_PILOT_RESPONSE_LEVEL,
        N2KHelpers.PGN_VESSEL_HEADING,
        N2KHelpers.PGN_WIND_DATA
    ];

    private readonly PcanInterface _pcan = new();
    private readonly FastPacketAssembler _fp = new();
    private readonly AutopilotState _state = new();
    private readonly ConcurrentQueue<string> _logQueue = new();
    private readonly AutoResetEvent _logSignal = new(false);
    private readonly Thread _logThread;
    private Timer? _txTimer;
    private bool _disposed;
    private byte _fpSeqCounter;
    private byte _pilotConfigSeqCounter;

    [ObservableProperty] private string _selectedChannel = "PCAN_USBBUS1";
    [ObservableProperty] private byte _sourceAddress = 0x23;
    [ObservableProperty] private bool _isConnected;
    [ObservableProperty] private string _connectionStatus = "Disconnected";

    [ObservableProperty] private string _modeDisplay = "STANDBY";
    [ObservableProperty] private string _statusDisplay = "-";
    [ObservableProperty] private string _lockedHdgDisplay = "000.0°";
    [ObservableProperty] private string _currentHdgDisplay = "000.0°";
    [ObservableProperty] private string _windAngleDisplay = "---";
    [ObservableProperty] private byte _levelOfService = 4;
    [ObservableProperty] private byte _responseLevel = 1;
    [ObservableProperty] private uint _statusBitmask;

    [ObservableProperty] private string _lockedHdgInput = "0.0";
    [ObservableProperty] private string _currentHdgInput = "0.0";

    public IReadOnlyList<string> ChannelNames { get; } =
        PcanInterface.Channels.Select(c => c.name).ToList();

    public MainViewModel()
    {
        _logThread = new Thread(LogLoop)
        {
            IsBackground = true,
            Name = "PacketLogWriter"
        };
        _logThread.Start();

        _pcan.FrameReceived += OnFrameReceived;
        _pcan.StatusChanged += s =>
        {
            Application.Current?.Dispatcher.BeginInvoke(() =>
            {
                ConnectionStatus = s;
                IsConnected = _pcan.IsConnected;
            });
        };

        RefreshDisplay();
    }

    [RelayCommand]
    private async Task Connect()
    {
        var ch = PcanInterface.Channels.FirstOrDefault(c => c.name == SelectedChannel);
        if (ch.name == null)
            return;

        _state.SourceAddress = SourceAddress;
        try { File.Delete(PacketLogPath); } catch { }
        ConnectionStatus = "Connecting...";

        bool ok = await Task.Run(() => _pcan.Connect(ch.handle));
        if (!ok)
            return;

        IsConnected = true;
        _txTimer = new Timer(OnTxTimer, null, 100, 100);
    }

    [RelayCommand]
    private void Disconnect()
    {
        _txTimer?.Dispose();
        _txTimer = null;
        _fp.Reset();
        _pcan.Disconnect();
        IsConnected = false;
    }

    [RelayCommand]
    private void SetStandby() => ApplyMode((ushort)PilotMode.Standby, (ushort)PilotStatus.None);

    [RelayCommand]
    private void SetAutoHeading() => ApplyMode((ushort)PilotMode.AutoHeading, (ushort)PilotStatus.EngageAuto);

    [RelayCommand]
    private void SetWind() => ApplyMode((ushort)PilotMode.Wind, (ushort)PilotStatus.EngageWind);

    [RelayCommand]
    private void SetTrack() => ApplyMode((ushort)PilotMode.Track, (ushort)PilotStatus.EngageAuto);

    [RelayCommand]
    private void SetNFU() => ApplyMode(_state.Mode, (ushort)PilotStatus.NFU);

    [RelayCommand]
    private void ApplyLockedHeading()
    {
        if (!double.TryParse(LockedHdgInput, out double deg))
            return;

        _state.LockedHeadingDeg = deg % 360.0;
        RefreshDisplay();
        SendLockedHeading();
    }

    [RelayCommand]
    private void ApplyCurrentHeading()
    {
        if (!double.TryParse(CurrentHdgInput, out double deg))
            return;

        _state.CurrentHeadingDeg = deg % 360.0;
        RefreshDisplay();
        SendHeading();
    }

    [RelayCommand]
    private void AdjustLockedHdgPlus1() => AdjustLockedHdg(+1);

    [RelayCommand]
    private void AdjustLockedHdgMinus1() => AdjustLockedHdg(-1);

    [RelayCommand]
    private void AdjustLockedHdgPlus10() => AdjustLockedHdg(+10);

    [RelayCommand]
    private void AdjustLockedHdgMinus10() => AdjustLockedHdg(-10);

    [RelayCommand]
    private void SendAllNow() => TransmitAll();

    private void ApplyMode(ushort mode, ushort status)
    {
        _state.Mode = mode;
        _state.Status = status;
        RefreshDisplay();
        SendModeStatus();
    }

    private void AdjustLockedHdg(double delta)
    {
        _state.LockedHeadingDeg = (_state.LockedHeadingDeg + delta + 360.0) % 360.0;
        LockedHdgInput = _state.LockedHeadingDeg.ToString("F1");
        RefreshDisplay();
        SendLockedHeading();
    }

    private void OnTxTimer(object? state)
    {
        try { TransmitAll(); }
        catch { }
    }

    private void TransmitAll()
    {
        SendModeStatus();
        SendLockedHeading();
        SendHeading();
        SendWindDatum();
        SendResponseLevel();
    }

    private void SendModeStatus()
    {
        var data = RaymarineMessages.EncodeModeStatus(_state.Mode, _state.Status, _state.LevelOfSvc);
        var canId = N2KHelpers.BuildCanIdBroadcast(N2KHelpers.PGN_PILOT_MODE_STATUS, _state.SourceAddress);
        if (_pcan.Send(canId, data))
            WriteCanDump(canId, data);
    }

    private void SendLockedHeading()
    {
        var data = RaymarineMessages.EncodeLockedHeading(_state.LockedHeading, _state.LockedHeading);
        var canId = N2KHelpers.BuildCanIdBroadcast(N2KHelpers.PGN_PILOT_LOCKED_HEADING, _state.SourceAddress);
        if (_pcan.Send(canId, data))
            WriteCanDump(canId, data);
    }

    private void SendHeading()
    {
        var data = RaymarineMessages.EncodeHeading(_state.CurrentHeading, _state.CurrentHeading);
        var canId = N2KHelpers.BuildCanIdBroadcast(N2KHelpers.PGN_PILOT_HEADING, _state.SourceAddress);
        if (_pcan.Send(canId, data))
            WriteCanDump(canId, data);
    }

    private void SendGroupFunctionAck(uint pgn, byte destAddr)
    {
        var payload = RaymarineMessages.EncodeGroupFunctionAck(pgn);
        var seq = _fpSeqCounter;
        _fpSeqCounter = (byte)((seq + 1) & 0x07);
        var frames = RaymarineMessages.BuildFastPacketFrames(payload, seq);
        var canId = N2KHelpers.BuildCanIdAddressed(
            N2KHelpers.PGN_GROUP_FUNCTION,
            destAddr,
            _state.SourceAddress,
            priority: 3);

        foreach (var frame in frames)
        {
            if (_pcan.Send(canId, frame))
                WriteCanDump(canId, frame);
        }
    }

    private void SendResponseLevel()
    {
        var data = RaymarineMessages.EncodeResponseLevel(_state.ResponseLevel, _state.ResponseMin, _state.ResponseMax);
        var canId = N2KHelpers.BuildCanIdBroadcast(N2KHelpers.PGN_PILOT_RESPONSE_LEVEL, _state.SourceAddress);
        if (_pcan.Send(canId, data))
            WriteCanDump(canId, data);
    }

    private void SendWindDatum()
    {
        if (_state.WindAngle == 0xFFFF)
            return;

        var data = RaymarineMessages.EncodeWindDatum(_state.WindAngle, _state.WindAngle, _state.WindType);
        var canId = N2KHelpers.BuildCanIdBroadcast(N2KHelpers.PGN_PILOT_WIND_DATUM, _state.SourceAddress);
        if (_pcan.Send(canId, data))
            WriteCanDump(canId, data);
    }

    private void SendPilotConfigurationResponse(byte destAddr, byte[] payload)
    {
        var seq = _pilotConfigSeqCounter;
        _pilotConfigSeqCounter = (byte)((seq + 1) & 0x07);
        var frames = RaymarineMessages.BuildFastPacketFrames(payload, seq);
        var canId = N2KHelpers.BuildCanIdAddressed(
            N2KHelpers.PGN_PILOT_CONFIGURATION,
            destAddr,
            _state.SourceAddress,
            priority: 7);

        foreach (var frame in frames)
        {
            if (_pcan.Send(canId, frame))
                WriteCanDump(canId, frame);
        }
    }

    private bool TryRespondToPilotConfigurationRequest(byte[] payload, byte src)
    {
        var (propId, itemCode, valid) = RaymarineMessages.DecodePilotConfigurationRequest(payload);
        if (!valid)
            return false;

        byte[]? reply = (propId, itemCode) switch
        {
            (RaymarineMessages.PilotConfigListPropId, 0x0000) =>
                RaymarineMessages.EncodePilotConfigurationList(itemCode, RootPilotMenus),
            (RaymarineMessages.PilotConfigListPropId, 0x2801) =>
                RaymarineMessages.EncodePilotConfigurationList(itemCode, Menu2801Items),
            (RaymarineMessages.PilotConfigListPropId, 0x5016) =>
                RaymarineMessages.EncodePilotConfigurationList(itemCode, SupportedVesselHullTypes),
            (_, 0x5010) =>
                RaymarineMessages.EncodePilotConfigurationEnum(itemCode, 0),
            (_, 0x5011) =>
                RaymarineMessages.EncodePilotConfigurationSignedAngle(itemCode, 0),
            (_, 0x500F) =>
                RaymarineMessages.EncodePilotConfigurationEnum(itemCode, _state.WindType),
            (_, 0x5016) =>
                RaymarineMessages.EncodePilotConfigurationHullType(_state.VesselHullType),
            (_, 0x501A) =>
                RaymarineMessages.EncodePilotConfigurationSignedAngle(itemCode, _state.MaxCompassDeviation),
            (_, 0x5023) =>
                RaymarineMessages.EncodePilotConfigurationEnum(itemCode, _state.CompassLinearisationProgress),
            (_, 0x5026) =>
                RaymarineMessages.EncodePilotConfigurationEnum(itemCode, _state.AutoTurnEnabled ? (byte)1 : (byte)0),
            (_, 0x5027) =>
                RaymarineMessages.EncodePilotConfigurationTime(itemCode, _state.AutoTurnTimeout),
            _ => null
        };

        if (reply == null)
            return false;

        SendPilotConfigurationResponse(src, reply);
        return true;
    }

    private void OnFrameReceived(CanFrame frame)
    {
        WriteCanDump(frame.Id, frame.Data, frame.Len);
        var (pgn, src, dest) = N2KHelpers.DecodeCanId(frame.Id);

        if (src == _state.SourceAddress)
            return;

        if (pgn == N2KHelpers.PGN_VESSEL_HEADING)
        {
            if (TryProcessVesselHeading(frame.Data, frame.Len))
            {
                SendHeading();
                Application.Current?.Dispatcher.BeginInvoke(RefreshDisplay);
            }

            return;
        }

        if (pgn == N2KHelpers.PGN_WIND_DATA)
        {
            if (TryProcessWindData(frame.Data, frame.Len))
            {
                SendWindDatum();
                Application.Current?.Dispatcher.BeginInvoke(RefreshDisplay);
            }

            return;
        }

        if (pgn != N2KHelpers.PGN_GROUP_FUNCTION)
            return;

        if (dest != _state.SourceAddress && dest != N2KHelpers.BROADCAST_ADDR)
            return;

        var payload = _fp.Feed(pgn, src, frame.Data);
        if (payload == null)
            return;

        var (hdg, hdgValid) = RaymarineMessages.DecodeGroupFunctionLockedHeading(payload);
        if (hdgValid)
        {
            _state.LockedHeading = hdg;
            SendGroupFunctionAck(N2KHelpers.PGN_PILOT_LOCKED_HEADING, src);
            SendLockedHeading();

            Application.Current?.Dispatcher.BeginInvoke(() =>
            {
                LockedHdgInput = _state.LockedHeadingDeg.ToString("F1");
                RefreshDisplay();
            });
            return;
        }

        if (TryRespondToPilotConfigurationRequest(payload, src))
            return;

        ProcessGroupFunction(payload, src);
    }

    private bool TryProcessWindData(byte[] data, byte len)
    {
        if (len < 6 || data.Length < 6)
            return false;

        ushort angle = (ushort)(data[3] | (data[4] << 8));
        if (angle == 0xFFFF)
            return false;

        const byte apparentWindReference = 2;
        byte reference = (byte)(data[5] & 0x07);
        if (reference != apparentWindReference && _state.WindAngle != 0xFFFF)
            return false;

        _state.WindAngle = angle;
        return true;
    }

    private bool TryProcessVesselHeading(byte[] data, byte len)
    {
        if (len < 3 || data.Length < 3)
            return false;

        ushort heading = (ushort)(data[1] | (data[2] << 8));
        if (heading == 0xFFFF)
            return false;

        _state.CurrentHeading = heading;
        return true;
    }

    private void ProcessGroupFunction(byte[] payload, byte fromSrc)
    {
        var (mode, status, valid) = RaymarineMessages.DecodeGroupFunctionCommand(payload);
        if (!valid)
            return;

        if (mode != 0xFFFF)
            _state.Mode = mode;

        if (status != 0xFFFF)
            _state.Status = status;

        SendGroupFunctionAck(N2KHelpers.PGN_PILOT_MODE_STATUS, fromSrc);
        SendModeStatus();

        Application.Current?.Dispatcher.BeginInvoke(RefreshDisplay);
    }

    private void RefreshDisplay()
    {
        ModeDisplay = _state.ModeString;
        StatusDisplay = _state.StatusString;
        LockedHdgDisplay = $"{_state.LockedHeadingDeg:F1}°";
        CurrentHdgDisplay = $"{_state.CurrentHeadingDeg:F1}°";
        WindAngleDisplay = _state.WindAngle == 0xFFFF
            ? "---"
            : $"{N2KHelpers.AngleToDeg(_state.WindAngle):F1}°";
        LevelOfService = _state.LevelOfSvc;
        ResponseLevel = _state.ResponseLevel;
        StatusBitmask = _state.StatusBitmask;
    }

    private void WriteCanDump(uint canId, byte[] data, byte len = 8)
    {
        EnqueueLogLine(canId, data, len);
    }

    private void LogLoop()
    {
        while (true)
        {
            _logSignal.WaitOne();

            var batch = new List<string>();
            while (_logQueue.TryDequeue(out var line))
                batch.Add(line);

            if (batch.Count == 0)
            {
                if (_disposed)
                    return;

                continue;
            }

            try { File.AppendAllLines(PacketLogPath, batch); }
            catch { }

            if (_disposed && _logQueue.IsEmpty)
                return;
        }
    }

    private void EnqueueLogLine(uint canId, byte[] data, byte len)
    {
        var (pgn, _, _) = N2KHelpers.DecodeCanId(canId);
        if (!LoggedPgns.Contains(pgn))
            return;

        double ts = (DateTimeOffset.UtcNow.Ticks - DateTimeOffset.UnixEpoch.Ticks) / 1e7;
        int count = Math.Min(len, data.Length);
        var hex = string.Concat(data.Take(count).Select(static b => b.ToString("X2")));
        _logQueue.Enqueue($"({ts:F6}) can0 {canId:X8}#{hex}");
        _logSignal.Set();
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        _txTimer?.Dispose();
        _txTimer = null;
        _logSignal.Set();
        _pcan.Dispose();
    }
}
