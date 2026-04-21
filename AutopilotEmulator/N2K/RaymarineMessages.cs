using System;

namespace AutopilotEmulator.N2K;

/// <summary>
/// Encode/decode for Raymarine proprietary STNG single-frame PGNs.
/// Frame layout shared by all Raymarine pilot PGNs:
///   [0-1]  Manufacturer field (Raymarine 0x73B, Marine industry 4)
///   [2-N]  PGN-specific data
///   rest   0xFF padding
/// </summary>
public static class RaymarineMessages
{
    public const byte PilotConfigListPropId = 0x6B;
    private const byte PilotConfigPropId = 0x6C;
    private const byte PilotConfigReplyMfrByte1 = 0x9F;
    private const ushort PilotConfigItemWindType = 0x500F;
    private const ushort PilotConfigItemVesselHullType = 0x5016;
    private const ushort PilotConfigItemCompassLinearisationProgress = 0x5023;
    private const ushort PilotConfigItemAutoTurnEnabled = 0x5026;
    private const ushort PilotConfigItemMaxCompassDeviation = 0x501A;
    private const ushort PilotConfigItemAutoTurnTimeout = 0x5027;

    // ──────────────────────────────────────────────────────────
    //  PGN 0xFF63 — Pilot Mode + Status + Level-of-Service
    //  This is the PRESENCE DETECTION PGN: MFD detects pilot
    //  by watching for this PGN on the bus.
    //  [0-1]  mfr field
    //  [2-3]  ST2_AUTOPILOT_MODE_T  (uint16 LE, 0xFFFF = invalid)
    //  [4-5]  ST2_AUTOPILOT_MODE_STATUS_T (uint16 LE)
    //  [6]    Level-of-service (uint8)
    //  [7]    0xFF
    // ──────────────────────────────────────────────────────────
    public static byte[] EncodeModeStatus(ushort mode, ushort status, byte los = 4)
    {
        var d = new byte[8];
        d[0] = N2KHelpers.MFR_BYTE0;
        d[1] = N2KHelpers.MFR_BYTE1;
        d[2] = (byte)(mode & 0xFF);
        d[3] = (byte)(mode >> 8);
        d[4] = (byte)(status & 0xFF);
        d[5] = (byte)(status >> 8);
        d[6] = los;
        d[7] = 0xFF;
        return d;
    }

    public static (ushort mode, ushort status, byte los) DecodeModeStatus(byte[] d)
    {
        ushort mode   = (ushort)(d[2] | (d[3] << 8));
        ushort status = (ushort)(d[4] | (d[5] << 8));
        byte   los    = d[6];
        return (mode, status, los);
    }

    // ──────────────────────────────────────────────────────────
    //  PGN 0xFF50 — Locked / Target Heading
    //  [0-1]  mfr field
    //  [2]    0xFF (reserved byte seen in practice)
    //  [3-4]  locked heading 1  (uint16 LE, 1/10000 rad)
    //  [5-6]  locked heading 2  (uint16 LE, 1/10000 rad)
    //  [7]    0xFF
    // ──────────────────────────────────────────────────────────
    public static byte[] EncodeLockedHeading(ushort hdg1, ushort hdg2 = 0xFFFF)
    {
        var d = new byte[8];
        d[0] = N2KHelpers.MFR_BYTE0;
        d[1] = N2KHelpers.MFR_BYTE1;
        d[2] = 0xFF;
        d[3] = (byte)(hdg1 & 0xFF);
        d[4] = (byte)(hdg1 >> 8);
        d[5] = (byte)(hdg2 & 0xFF);
        d[6] = (byte)(hdg2 >> 8);
        d[7] = 0xFF;
        return d;
    }

    // ──────────────────────────────────────────────────────────
    //  PGN 0xFF4F — Current Heading
    //  [0-1]  mfr field
    //  [2]    0xFF
    //  [3-4]  heading 1  (uint16 LE, 1/10000 rad)
    //  [5-6]  heading 2  (uint16 LE, 1/10000 rad)
    //  [7]    0xFF
    // ──────────────────────────────────────────────────────────
    public static byte[] EncodeHeading(ushort hdg1, ushort hdg2 = 0xFFFF)
    {
        var d = new byte[8];
        d[0] = N2KHelpers.MFR_BYTE0;
        d[1] = N2KHelpers.MFR_BYTE1;
        d[2] = 0xFF;
        d[3] = (byte)(hdg1 & 0xFF);
        d[4] = (byte)(hdg1 >> 8);
        d[5] = (byte)(hdg2 & 0xFF);
        d[6] = (byte)(hdg2 >> 8);
        d[7] = 0xFF;
        return d;
    }

    // ──────────────────────────────────────────────────────────
    //  PGN 0xFF4E — Pilot Status Bitmask
    //  [0-1]  mfr field
    //  [2-5]  status bitmask (uint32 LE)
    //  [6-7]  0xFF
    // ──────────────────────────────────────────────────────────
    public static byte[] EncodePilotStatus(uint bitmask)
    {
        var d = new byte[8];
        d[0] = N2KHelpers.MFR_BYTE0;
        d[1] = N2KHelpers.MFR_BYTE1;
        d[2] = (byte)(bitmask & 0xFF);
        d[3] = (byte)((bitmask >> 8) & 0xFF);
        d[4] = (byte)((bitmask >> 16) & 0xFF);
        d[5] = (byte)((bitmask >> 24) & 0xFF);
        d[6] = 0xFF;
        d[7] = 0xFF;
        return d;
    }

    // ──────────────────────────────────────────────────────────
    //  PGN 0xFF42 — Response Level
    //  [0-1]  mfr field
    //  [2]    current response level (uint8, 0xFC = invalid)
    //  [3]    min level (uint8)
    //  [4]    max level (uint8)
    //  [5-7]  0xFF
    // ──────────────────────────────────────────────────────────
    public static byte[] EncodeResponseLevel(byte level, byte min = 1, byte max = 9)
    {
        var d = new byte[8];
        d[0] = N2KHelpers.MFR_BYTE0;
        d[1] = N2KHelpers.MFR_BYTE1;
        d[2] = level;
        d[3] = min;
        d[4] = max;
        d[5] = 0xFF; d[6] = 0xFF; d[7] = 0xFF;
        return d;
    }

    // ──────────────────────────────────────────────────────────
    //  PGN 0xFF41 — Wind Datum
    //  [0-1]  mfr field
    //  [2-3]  wind angle 1 (uint16 LE, 1/10000 rad, 0xFFFF = n/a)
    //  [4-5]  wind angle 2 (uint16 LE)
    //  [6]    wind type (low 3 bits) | wind trim high bits
    //  [7]    wind trim low byte
    // ──────────────────────────────────────────────────────────
    public static byte[] EncodeWindDatum(ushort angle1, ushort angle2 = 0xFFFF,
                                          byte windType = 0, short trim = 0)
    {
        var d = new byte[8];
        d[0] = N2KHelpers.MFR_BYTE0;
        d[1] = N2KHelpers.MFR_BYTE1;
        d[2] = (byte)(angle1 & 0xFF);
        d[3] = (byte)(angle1 >> 8);
        d[4] = (byte)(angle2 & 0xFF);
        d[5] = (byte)(angle2 >> 8);
        d[6] = (byte)((windType & 0x07) | ((trim & 0x1FFF) << 3));
        d[7] = (byte)((trim >> 5) & 0xFF);
        return d;
    }

    // ──────────────────────────────────────────────────────────
    //  PGN 126208 Group Function Command decoder
    //  The MFD sends 17-byte fast-packet payload to command the pilot.
    //  Payload layout (from CN2KAutoPilotCommandRequestACKHandler::EncodeParameters RE):
    //  [0]     0x01  (number of params)
    //  [1-2]   0xFE63 LE  (target PGN ref = 0xFF63 - 0x100)
    //  [3]     0x00
    //  [4]     0xF8  (command type / priority field)
    //  [5-8]   0x073B0404 LE  (Raymarine mfr + device identifier)
    //  [9-10]  0x0403 LE
    //  [11]    0x04
    //  [12-13] commanded_mode  LE (0xFFFF = not a mode command)
    //  [14]    0x05
    //  [15-16] commanded_status LE (0xFFFF = not a status command)
    // ──────────────────────────────────────────────────────────
    // Returns the target PGN of the group function command, or 0 if not a valid Raymarine command.
    private static uint DecodeGroupFunctionTargetPgn(byte[] payload)
    {
        if (payload.Length < 17) return 0;
        if (payload[0] != 0x01) return 0;                          // must be Command function code
        if (payload[7] != 0x3B || payload[8] != 0x07) return 0;   // must have Raymarine mfr code
        return (uint)(payload[1] | (payload[2] << 8) | (payload[3] << 16));
    }

    public static (ushort mode, ushort status, bool valid) DecodeGroupFunctionCommand(byte[] payload)
    {
        if (DecodeGroupFunctionTargetPgn(payload) != PGN_PILOT_MODE_STATUS)
            return (0xFFFF, 0xFFFF, false);

        ushort mode   = (ushort)(payload[12] | (payload[13] << 8));
        ushort status = (ushort)(payload[15] | (payload[16] << 8));
        return (mode, status, true);
    }

    public static (ushort hdg, bool valid) DecodeGroupFunctionLockedHeading(byte[] payload)
    {
        if (DecodeGroupFunctionTargetPgn(payload) != PGN_PILOT_LOCKED_HEADING)
            return (0xFFFF, false);

        ushort hdg = (ushort)(payload[15] | (payload[16] << 8));
        return (hdg, true);
    }

    public static (byte propId, ushort itemCode, bool valid) DecodePilotConfigurationRequest(byte[] payload)
    {
        if (payload.Length != 21)
            return (0, 0, false);

        if (payload[0] != 0x00 || payload[1] != 0x00 || payload[2] != 0xEF || payload[3] != 0x01)
            return (0, 0, false);

        if (payload[10] != 0x04 || payload[11] != 0x01 || payload[12] != 0x3B || payload[13] != 0x07)
            return (0, 0, false);

        byte propId = payload[17];
        if (payload[14] != 0x03 || payload[15] != 0x04 || payload[16] != 0x04 ||
            (propId != PilotConfigListPropId && propId != PilotConfigPropId) ||
            payload[18] != 0x05)
            return (0, 0, false);

        ushort itemCode = (ushort)(payload[19] | (payload[20] << 8));
        return (propId, itemCode, true);
    }

    public static byte[] EncodePilotConfigurationEnum(ushort itemCode, byte value)
    {
        return
        [
            N2KHelpers.MFR_BYTE0,
            PilotConfigReplyMfrByte1,
            PilotConfigPropId,
            (byte)(itemCode & 0xFF),
            (byte)(itemCode >> 8),
            0x01,
            0x01,
            0x00,
            value
        ];
    }

    public static byte[] EncodePilotConfigurationHullType(ushort hullType)
    {
        return
        [
            N2KHelpers.MFR_BYTE0,
            PilotConfigReplyMfrByte1,
            PilotConfigPropId,
            (byte)(PilotConfigItemVesselHullType & 0xFF),
            (byte)(PilotConfigItemVesselHullType >> 8),
            0x01,
            0x02,
            0x00,
            (byte)(hullType & 0xFF),
            (byte)(hullType >> 8)
        ];
    }

    public static byte[] EncodePilotConfigurationSignedAngle(ushort itemCode, short value)
    {
        return
        [
            N2KHelpers.MFR_BYTE0,
            PilotConfigReplyMfrByte1,
            PilotConfigPropId,
            (byte)(itemCode & 0xFF),
            (byte)(itemCode >> 8),
            0x03,
            0x02,
            0x00,
            (byte)(value & 0xFF),
            (byte)((ushort)value >> 8)
        ];
    }

    public static byte[] EncodePilotConfigurationTime(ushort itemCode, ushort value)
    {
        return
        [
            N2KHelpers.MFR_BYTE0,
            PilotConfigReplyMfrByte1,
            PilotConfigPropId,
            (byte)(itemCode & 0xFF),
            (byte)(itemCode >> 8),
            0x02,
            0x02,
            0x00,
            (byte)(value & 0xFF),
            (byte)(value >> 8)
        ];
    }

    public static byte[] EncodePilotConfigurationList(ushort itemCode, params ushort[] values)
    {
        var payload = new byte[6 + values.Length * 2];
        payload[0] = N2KHelpers.MFR_BYTE0;
        payload[1] = PilotConfigReplyMfrByte1;
        payload[2] = PilotConfigListPropId;
        payload[3] = (byte)(itemCode & 0xFF);
        payload[4] = (byte)(itemCode >> 8);
        payload[5] = (byte)values.Length;

        for (int i = 0; i < values.Length; i++)
        {
            int offset = 6 + (i * 2);
            payload[offset] = (byte)(values[i] & 0xFF);
            payload[offset + 1] = (byte)(values[i] >> 8);
        }

        return payload;
    }

    // ──────────────────────────────────────────────────────────
    //  PGN 126208 Group Function Acknowledge encoder
    //  Standard N2K: function code 0x02, target PGN, PGN error, param count.
    //  Packed as fast-packet frames ready to transmit.
    // ──────────────────────────────────────────────────────────
    public static byte[] EncodeGroupFunctionAck(uint pgn)
    {
        return
        [
            0x02,                       // Acknowledge function code
            (byte)(pgn & 0xFF),
            (byte)((pgn >> 8)  & 0xFF),
            (byte)((pgn >> 16) & 0xFF),
            0x00,                       // PGN error code: OK
            0x00,                       // number of parameter errors: 0
        ];
    }

    /// <summary>Split a payload into N2K fast-packet CAN frames.</summary>
    public static byte[][] BuildFastPacketFrames(byte[] payload, byte seqNum)
    {
        int extraBytes  = Math.Max(0, payload.Length - 6);
        int numFrames   = 1 + (int)Math.Ceiling(extraBytes / 7.0);
        var frames      = new byte[numFrames][];

        // Frame 0: [seq|0, totalLen, up to 6 payload bytes, 0xFF pad]
        var f0   = new byte[8];
        f0[0]    = (byte)((seqNum & 0x07) << 5);
        f0[1]    = (byte)payload.Length;
        int copy = Math.Min(6, payload.Length);
        Array.Copy(payload, 0, f0, 2, copy);
        for (int i = 2 + copy; i < 8; i++) f0[i] = 0xFF;
        frames[0] = f0;

        int offset = 6;
        for (int fi = 1; fi < numFrames; fi++)
        {
            var fn = new byte[8];
            fn[0]  = (byte)(((seqNum & 0x07) << 5) | fi);
            int n  = Math.Min(7, payload.Length - offset);
            Array.Copy(payload, offset, fn, 1, n);
            for (int i = 1 + n; i < 8; i++) fn[i] = 0xFF;
            offset += n;
            frames[fi] = fn;
        }
        return frames;
    }

    private const uint PGN_PILOT_MODE_STATUS    = N2KHelpers.PGN_PILOT_MODE_STATUS;
    private const uint PGN_PILOT_LOCKED_HEADING = N2KHelpers.PGN_PILOT_LOCKED_HEADING;
}
