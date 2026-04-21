using System;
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
    private static readonly string PacketLogPath =
        Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "packets.log");

    private static readonly HashSet<uint> LoggedPgns =
    [
        N2KHelpers.PGN_GROUP_FUNCTION,
        N2KHelpers.PGN_PILOT_MODE_STATUS,
        N2KHelpers.PGN_PILOT_HEADING,
        N2KHelpers.PGN_PILOT_LOCKED_HEADING,
        N2KHelpers.PGN_PILOT_RESPONSE_LEVEL
    ];

    private readonly PcanInterface _pcan = new();
    private readonly FastPacketAssembler _fp = new();
    private readonly AutopilotState _state = new();
    private Timer? _txTimer;
    private bool _disposed;
    private byte _fpSeqCounter;

    [ObservableProperty] private string _selectedChannel = "PCAN_USBBUS1";
    [ObservableProperty] private byte _sourceAddress = 0x23;
    [ObservableProperty] private bool _isConnected;
    [ObservableProperty] private string _connectionStatus = "Disconnected";

    [ObservableProperty] private string _modeDisplay = "STANDBY";
    [ObservableProperty] private string _statusDisplay = "-";
    [ObservableProperty] private string _lockedHdgDisplay = "000.0°";
    [ObservableProperty] private string _currentHdgDisplay = "000.0°";
    [ObservableProperty] private byte _levelOfService = 4;
    [ObservableProperty] private byte _responseLevel = 5;
    [ObservableProperty] private uint _statusBitmask;

    [ObservableProperty] private string _lockedHdgInput = "0.0";
    [ObservableProperty] private string _currentHdgInput = "0.0";

    public IReadOnlyList<string> ChannelNames { get; } =
        PcanInterface.Channels.Select(c => c.name).ToList();

    public MainViewModel()
    {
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
        var canId = N2KHelpers.BuildCanIdAddressed(N2KHelpers.PGN_GROUP_FUNCTION, destAddr, _state.SourceAddress);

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

    private void OnFrameReceived(CanFrame frame)
    {
        WriteCanDump(frame.Id, frame.Data, frame.Len);
        var (pgn, src, dest) = N2KHelpers.DecodeCanId(frame.Id);

        if (src == _state.SourceAddress)
            return;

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
            SendLockedHeading();
            SendGroupFunctionAck(N2KHelpers.PGN_PILOT_LOCKED_HEADING, src);

            Application.Current?.Dispatcher.BeginInvoke(() =>
            {
                LockedHdgInput = _state.LockedHeadingDeg.ToString("F1");
                RefreshDisplay();
            });
            return;
        }

        Application.Current?.Dispatcher.BeginInvoke(() => ProcessGroupFunction(payload, src));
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

        RefreshDisplay();
        SendModeStatus();
        SendGroupFunctionAck(N2KHelpers.PGN_PILOT_MODE_STATUS, fromSrc);
    }

    private void RefreshDisplay()
    {
        ModeDisplay = _state.ModeString;
        StatusDisplay = _state.StatusString;
        LockedHdgDisplay = $"{_state.LockedHeadingDeg:F1}°";
        CurrentHdgDisplay = $"{_state.CurrentHeadingDeg:F1}°";
        LevelOfService = _state.LevelOfSvc;
        ResponseLevel = _state.ResponseLevel;
        StatusBitmask = _state.StatusBitmask;
    }

    private static void WriteCanDump(uint canId, byte[] data, byte len = 8)
    {
        try
        {
            var (pgn, _, _) = N2KHelpers.DecodeCanId(canId);
            if (!LoggedPgns.Contains(pgn))
                return;

            double ts = (DateTimeOffset.UtcNow.Ticks - DateTimeOffset.UnixEpoch.Ticks) / 1e7;
            int count = Math.Min(len, data.Length);
            var hex = string.Concat(data.Take(count).Select(static b => b.ToString("X2")));
            File.AppendAllText(PacketLogPath, $"({ts:F6}) can0 {canId:X8}#{hex}\n");
        }
        catch { }
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        _txTimer?.Dispose();
        _txTimer = null;
        _pcan.Dispose();
    }
}
