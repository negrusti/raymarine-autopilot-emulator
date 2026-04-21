using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;

namespace AutopilotEmulator.Pcan;

public class CanFrame
{
    public uint   Id;
    public byte[] Data = new byte[8];
    public byte   Len;
}

public class PcanInterface : IDisposable
{
    private ushort      _channel;
    private Thread?     _rxThread;
    private volatile bool _running;
    private bool _disposed;

    public event Action<CanFrame>? FrameReceived;
    public event Action<string>?   StatusChanged;

    public static IReadOnlyList<(string name, ushort handle)> Channels { get; } =
    [
        ("PCAN_USBBUS1", TPCANHandle.PCAN_USBBUS1),
        ("PCAN_USBBUS2", TPCANHandle.PCAN_USBBUS2),
        ("PCAN_USBBUS3", TPCANHandle.PCAN_USBBUS3),
        ("PCAN_USBBUS4", TPCANHandle.PCAN_USBBUS4),
        ("PCAN_USBBUS5", TPCANHandle.PCAN_USBBUS5),
        ("PCAN_USBBUS6", TPCANHandle.PCAN_USBBUS6),
        ("PCAN_USBBUS7", TPCANHandle.PCAN_USBBUS7),
        ("PCAN_USBBUS8", TPCANHandle.PCAN_USBBUS8),
    ];

    public bool IsConnected { get; private set; }

    public bool Connect(ushort channel)
    {
        _channel = channel;
        uint status = PCANBasic.Initialize(channel, TPCANBaudrate.PCAN_BAUD_250K);
        if (status != TPCANStatus.PCAN_ERROR_OK)
        {
            StatusChanged?.Invoke($"Init failed: {PCANBasic.ErrorText(status)}");
            return false;
        }
        IsConnected = true;
        _running    = true;
        _rxThread   = new Thread(RxLoop)
        {
            IsBackground = true,
            Name = "PCAN-RX",
            Priority = ThreadPriority.AboveNormal
        };
        _rxThread.Start();
        StatusChanged?.Invoke("Connected");
        return true;
    }

    public void Disconnect()
    {
        _running = false;
        if (IsConnected)
        {
            PCANBasic.Uninitialize(_channel);
            IsConnected = false;
        }
        StatusChanged?.Invoke("Disconnected");
    }

    public string? LastTxError { get; private set; }

    public bool Send(uint canId, byte[] data, byte len = 8)
    {
        if (!IsConnected) return false;
        try
        {
            var msg = new TPCANMsg
            {
                ID      = canId,
                MSGTYPE = TPCANMessageType.PCAN_MESSAGE_EXTENDED,
                LEN     = len,
                DATA    = new byte[8]
            };
            Array.Copy(data, msg.DATA, Math.Min(data.Length, 8));
            uint status = PCANBasic.Write(_channel, ref msg);
            if (status == TPCANStatus.PCAN_ERROR_OK)
            {
                LastTxError = null;
                return true;
            }
            LastTxError = $"TX 0x{status:X}: {PCANBasic.ErrorText(status)}";
            StatusChanged?.Invoke(LastTxError);
            return false;
        }
        catch (Exception ex)
        {
            LastTxError = $"TX exception: {ex.Message}";
            StatusChanged?.Invoke(LastTxError);
            return false;
        }
    }

    private void RxLoop()
    {
        int busErrCount = 0;
        while (_running)
        {
            try
            {
                uint status = PCANBasic.Read(_channel, out TPCANMsg msg, out _);
                if (status == TPCANStatus.PCAN_ERROR_OK)
                {
                    busErrCount = 0;
                    if ((msg.MSGTYPE & TPCANMessageType.PCAN_MESSAGE_STATUS) == 0 &&
                        (msg.MSGTYPE & TPCANMessageType.PCAN_MESSAGE_EXTENDED) != 0)
                    {
                        var frame = new CanFrame
                        {
                            Id   = msg.ID,
                            Len  = msg.LEN,
                            Data = new byte[8]
                        };
                        if (msg.DATA != null)
                            Array.Copy(msg.DATA, frame.Data, Math.Min(msg.DATA.Length, 8));
                        FrameReceived?.Invoke(frame);
                    }
                }
                else if (status == TPCANStatus.PCAN_ERROR_QRCVEMPTY)
                {
                    Thread.Sleep(0);
                }
                else if ((status & TPCANStatus.PCAN_ERROR_BUSOFF) != 0)
                {
                    StatusChanged?.Invoke($"Bus-off (0x{status:X}) — reset");
                    PCANBasic.Reset(_channel);
                    Thread.Sleep(100);
                    busErrCount = 0;
                }
                else if (status != TPCANStatus.PCAN_ERROR_OK)
                {
                    busErrCount++;
                    if (busErrCount > 100)
                    {
                        StatusChanged?.Invoke($"RX error 0x{status:X}: {PCANBasic.ErrorText(status)}");
                        busErrCount = 0;
                    }
                    Thread.Sleep(10);
                }
            }
            catch (Exception ex)
            {
                StatusChanged?.Invoke($"RX exception: {ex.Message}");
                Thread.Sleep(200);
            }
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        Disconnect();
    }
}
