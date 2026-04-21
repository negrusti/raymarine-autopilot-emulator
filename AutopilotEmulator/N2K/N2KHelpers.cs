using System;
using System.Collections.Generic;
using System.Linq;

namespace AutopilotEmulator.N2K;

public static class N2KHelpers
{
    public const uint PGN_VESSEL_HEADING         = 0x1F112; // 127250 - standard NMEA 2000 vessel heading
    public const uint PGN_WIND_DATA              = 0x1FD02; // 130306 - standard NMEA 2000 wind data
    // Raymarine proprietary PGNs (all PDU2 / broadcast, PF=0xFF)
    public const uint PGN_PILOT_WIND_DATUM       = 0xFF41; // 65345 - wind angle + trim
    public const uint PGN_PILOT_RESPONSE_LEVEL   = 0xFF42; // 65346 - response level + limits
    public const uint PGN_PILOT_RUDDER_GAIN      = 0xFF44; // 65348 - rudder gain + limits
    public const uint PGN_PILOT_STATUS           = 0xFF4E; // 65358 - 32-bit status bitmask
    public const uint PGN_PILOT_HEADING          = 0xFF4F; // 65359 - current heading x2
    public const uint PGN_PILOT_LOCKED_HEADING   = 0xFF50; // 65360 - locked/target heading x2
    public const uint PGN_PILOT_MODE_STATUS      = 0xFF63; // 65379 - mode + status + LOS  ← presence detection
    // Standard N2K (PDU1, addressed)
    public const uint PGN_GROUP_FUNCTION         = 0x1ED00; // 126208 - commands from MFD
    public const uint PGN_PILOT_CONFIGURATION    = 0x1EF00; // 126720 - Raymarine pilot configuration
    public const uint PGN_ISO_REQUEST            = 0xEA00;  // 59904
    public const uint PGN_ISO_ADDRESS_CLAIM      = 0xEE00;  // 60928
    public const uint PGN_PRODUCT_INFO          = 0x1F014;  // 126996

    public const ushort MANUFACTURER_RAYMARINE = 0x073B; // 1851
    public const byte   INDUSTRY_MARINE        = 4;
    public const byte   DEFAULT_PRIORITY       = 6;
    public const byte   BROADCAST_ADDR         = 0xFF;

    // Manufacturer field (bytes 0-1 of every Raymarine proprietary frame)
    // bits 0-10: manufacturer code, bits 11-12: reserved, bits 13-15: industry group
    public static readonly byte MFR_BYTE0 = (byte)(MANUFACTURER_RAYMARINE & 0xFF);        // 0x3B
    public static readonly byte MFR_BYTE1 = (byte)(((MANUFACTURER_RAYMARINE >> 8) & 0x07) | (INDUSTRY_MARINE << 5)); // 0x87

    /// <summary>Build 29-bit extended CAN ID for a PDU2 (broadcast) message.</summary>
    public static uint BuildCanIdBroadcast(uint pgn, byte src, byte priority = DEFAULT_PRIORITY)
    {
        uint dp = (pgn >> 16) & 0x1;
        uint pf = (pgn >> 8)  & 0xFF;
        uint ps = pgn         & 0xFF;
        return ((uint)priority << 26) | (dp << 24) | (pf << 16) | (ps << 8) | src;
    }

    /// <summary>Build 29-bit extended CAN ID for a PDU1 (addressed) message.</summary>
    public static uint BuildCanIdAddressed(uint pgn, byte dest, byte src, byte priority = DEFAULT_PRIORITY)
    {
        uint dp = (pgn >> 16) & 0x1;
        uint pf = (pgn >> 8)  & 0xFF;
        return ((uint)priority << 26) | (dp << 24) | (pf << 16) | ((uint)dest << 8) | src;
    }

    /// <summary>Decode a 29-bit extended CAN ID into PGN, source address, and destination address.</summary>
    public static (uint pgn, byte src, byte dest) DecodeCanId(uint canId)
    {
        uint pf  = (canId >> 16) & 0xFF;
        uint ps  = (canId >> 8)  & 0xFF;
        uint dp  = (canId >> 24) & 0x1;
        byte src = (byte)(canId & 0xFF);

        uint pgn;
        byte dest;
        if (pf >= 240) // PDU2 — broadcast
        {
            pgn  = (dp << 16) | (pf << 8) | ps;
            dest = BROADCAST_ADDR;
        }
        else // PDU1 — addressed
        {
            pgn  = (dp << 16) | (pf << 8);
            dest = (byte)ps;
        }
        return (pgn, src, dest);
    }

    /// <summary>Build the 2-byte manufacturer field for a Raymarine proprietary frame.</summary>
    public static byte[] MakeRaymarineMfrField() => [MFR_BYTE0, MFR_BYTE1];

    /// <summary>Convert 16-bit N2K angle (1/10000 rad) to degrees.</summary>
    public static double AngleToDeg(ushort raw) =>
        raw == 0xFFFF ? double.NaN : raw * (180.0 / Math.PI) / 10000.0;

    /// <summary>Convert degrees to 16-bit N2K angle (1/10000 rad).</summary>
    public static ushort DegToAngle(double deg) =>
        (ushort)Math.Round(deg * Math.PI / 180.0 * 10000.0);

    public static string HexDump(byte[] data) =>
        string.Join(" ", data.Select(b => b.ToString("X2")));

    public static string PgnName(uint pgn) => pgn switch
    {
        PGN_PILOT_WIND_DATUM     => "WIND_DATUM",
        PGN_PILOT_RESPONSE_LEVEL => "RESPONSE_LVL",
        PGN_PILOT_RUDDER_GAIN    => "RUDDER_GAIN",
        PGN_PILOT_STATUS         => "PILOT_STATUS",
        PGN_PILOT_HEADING        => "HEADING",
        PGN_PILOT_LOCKED_HEADING => "LOCKED_HDG",
        PGN_PILOT_MODE_STATUS    => "MODE_STATUS",
        PGN_GROUP_FUNCTION       => "GROUP_FUNC",
        PGN_PILOT_CONFIGURATION  => "PILOT_CFG",
        PGN_ISO_REQUEST          => "ISO_REQUEST",
        PGN_ISO_ADDRESS_CLAIM    => "ADDR_CLAIM",
        PGN_PRODUCT_INFO         => "PRODUCT_INFO",
        PGN_VESSEL_HEADING       => "VESSEL_HEADING",
        PGN_WIND_DATA            => "WIND_DATA",
        _                        => $"0x{pgn:X5}"
    };
}

/// <summary>Pilot mode values — sent in Group Function commands from MFD.</summary>
public enum PilotMode : ushort
{
    Standby            = 0,
    StandbyAlt         = 64,    // 0x40
    CalDockside        = 96,    // 0x60
    Wind               = 256,   // 0x100
    TurnStandby        = 288,   // 0x120
    TurnAuto           = 289,   // 0x121
    TurnWind           = 290,   // 0x122
    Track              = 384,   // 0x180
    AutoHeading        = 385,   // 0x181
    Unknown            = 0xFFFF
}

/// <summary>Pilot status values — sent in Group Function commands from MFD.</summary>
public enum PilotStatus : ushort
{
    None               = 0,
    EngageAuto         = 3,
    EngageWind         = 4,
    NFU                = 12,
    CalStep1           = 17,
    CalStep2           = 19,
    CalStep3           = 20,
    Invalid            = 0xFFFF
}
