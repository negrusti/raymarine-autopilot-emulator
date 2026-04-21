using System.Runtime.InteropServices;

namespace AutopilotEmulator.Pcan;

// P/Invoke wrapper for PCANBasic.dll (installed with PEAK PCAN drivers in System32)

public static class TPCANStatus
{
    public const uint PCAN_ERROR_OK          = 0x00000;
    public const uint PCAN_ERROR_XMTFULL     = 0x00001;
    public const uint PCAN_ERROR_OVERRUN      = 0x00002;
    public const uint PCAN_ERROR_BUSLIGHT     = 0x00004;
    public const uint PCAN_ERROR_BUSHEAVY     = 0x00008;
    public const uint PCAN_ERROR_BUSPASSIVE   = 0x40000;
    public const uint PCAN_ERROR_BUSOFF       = 0x00010;
    public const uint PCAN_ERROR_ANYBUSERR    = 0x4001C;
    public const uint PCAN_ERROR_QRCVEMPTY    = 0x00020;
    public const uint PCAN_ERROR_QOVERRUN     = 0x00040;
    public const uint PCAN_ERROR_QXMTFULL    = 0x00080;
    public const uint PCAN_ERROR_REGTEST      = 0x00100;
    public const uint PCAN_ERROR_NODRIVER     = 0x00200;
    public const uint PCAN_ERROR_HWINUSE      = 0x00400;
    public const uint PCAN_ERROR_NETINUSE     = 0x00800;
    public const uint PCAN_ERROR_ILLHW        = 0x01400;
    public const uint PCAN_ERROR_ILLNET       = 0x01800;
    public const uint PCAN_ERROR_ILLCLIENT    = 0x01C00;
    public const uint PCAN_ERROR_ILLOPERATION = 0x02000;
    public const uint PCAN_ERROR_RESOURCE     = 0x02000;
    public const uint PCAN_ERROR_ILLPARAMTYPE = 0x04000;
    public const uint PCAN_ERROR_ILLPARAMVAL  = 0x08000;
    public const uint PCAN_ERROR_UNKNOWN      = 0x10000;
    public const uint PCAN_ERROR_ILLDATA      = 0x20000;
    public const uint PCAN_ERROR_CAUTION      = 0x20000;
    public const uint PCAN_ERROR_INITIALIZE   = 0x40000;
    public const uint PCAN_ERROR_ILLOPERATION2= 0x80000;
}

public static class TPCANHandle
{
    public const ushort PCAN_NONEBUS  = 0x00;
    public const ushort PCAN_USBBUS1  = 0x51;
    public const ushort PCAN_USBBUS2  = 0x52;
    public const ushort PCAN_USBBUS3  = 0x53;
    public const ushort PCAN_USBBUS4  = 0x54;
    public const ushort PCAN_USBBUS5  = 0x55;
    public const ushort PCAN_USBBUS6  = 0x56;
    public const ushort PCAN_USBBUS7  = 0x57;
    public const ushort PCAN_USBBUS8  = 0x58;
    public const ushort PCAN_LANBUS1  = 0x801;
}

public static class TPCANBaudrate
{
    public const ushort PCAN_BAUD_1M   = 0x0014;
    public const ushort PCAN_BAUD_800K = 0x0016;
    public const ushort PCAN_BAUD_500K = 0x001C;
    public const ushort PCAN_BAUD_250K = 0x011C; // NMEA 2000
    public const ushort PCAN_BAUD_125K = 0x031C;
    public const ushort PCAN_BAUD_100K = 0x432F;
    public const ushort PCAN_BAUD_95K  = 0xC34E;
    public const ushort PCAN_BAUD_83K  = 0x852B;
    public const ushort PCAN_BAUD_50K  = 0x472F;
    public const ushort PCAN_BAUD_47K  = 0x1414;
    public const ushort PCAN_BAUD_33K  = 0x8B2F;
    public const ushort PCAN_BAUD_20K  = 0x532F;
    public const ushort PCAN_BAUD_10K  = 0x672F;
    public const ushort PCAN_BAUD_5K   = 0x7F7F;
}

public static class TPCANMessageType
{
    public const byte PCAN_MESSAGE_STANDARD = 0x00;
    public const byte PCAN_MESSAGE_RTR      = 0x01;
    public const byte PCAN_MESSAGE_EXTENDED = 0x02;
    public const byte PCAN_MESSAGE_FD       = 0x04;
    public const byte PCAN_MESSAGE_BRS      = 0x08;
    public const byte PCAN_MESSAGE_ESI      = 0x10;
    public const byte PCAN_MESSAGE_ECHO     = 0x20;
    public const byte PCAN_MESSAGE_ERRFRAME = 0x40;
    public const byte PCAN_MESSAGE_STATUS   = 0x80;
}

[StructLayout(LayoutKind.Sequential)]
public struct TPCANMsg
{
    public uint ID;
    public byte MSGTYPE;
    public byte LEN;
    [MarshalAs(UnmanagedType.ByValArray, SizeConst = 8)]
    public byte[] DATA;
}

[StructLayout(LayoutKind.Sequential)]
public struct TPCANTimestamp
{
    public uint   millis;
    public ushort millis_overflow;
    public ushort micros;
}

public static class PCANBasic
{
    private const string DLL = "PCANBasic";

    [DllImport(DLL, EntryPoint = "CAN_Initialize")]
    public static extern uint Initialize(ushort Channel, ushort Btr0Btr1,
        byte HwType = 0, uint IOPort = 0, ushort Interrupt = 0);

    [DllImport(DLL, EntryPoint = "CAN_Uninitialize")]
    public static extern uint Uninitialize(ushort Channel);

    [DllImport(DLL, EntryPoint = "CAN_Reset")]
    public static extern uint Reset(ushort Channel);

    [DllImport(DLL, EntryPoint = "CAN_Read")]
    public static extern uint Read(ushort Channel, out TPCANMsg MessageBuffer,
        out TPCANTimestamp TimestampBuffer);

    [DllImport(DLL, EntryPoint = "CAN_Write")]
    public static extern uint Write(ushort Channel, ref TPCANMsg MessageBuffer);

    [DllImport(DLL, EntryPoint = "CAN_GetErrorText", CharSet = CharSet.Ansi)]
    public static extern uint GetErrorText(uint Error, ushort Language,
        [Out, MarshalAs(UnmanagedType.LPStr)] System.Text.StringBuilder Buffer);

    [DllImport(DLL, EntryPoint = "CAN_SetValue")]
    public static extern uint SetValue(ushort Channel, byte Parameter,
        ref uint NumericValue, uint BufferLength);

    public static string ErrorText(uint status)
    {
        var sb = new System.Text.StringBuilder(256);
        GetErrorText(status, 0, sb);
        return sb.ToString();
    }
}
