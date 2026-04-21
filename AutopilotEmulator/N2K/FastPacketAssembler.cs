using System;
using System.Collections.Concurrent;

namespace AutopilotEmulator.N2K;

/// <summary>
/// Reassembles NMEA 2000 fast-packet multi-frame messages.
/// Key: (PGN, srcAddress).  Value: in-progress assembly state.
/// </summary>
public class FastPacketAssembler
{
    private class Assembly
    {
        public byte[]  Data       = [];
        public int     TotalLen;
        public int     ReceivedBytes;
        public byte    SeqNum;
        public int     NextFrame;
    }

    private readonly ConcurrentDictionary<(uint pgn, byte src), Assembly> _assemblies = new();

    /// <summary>
    /// Feed a raw 8-byte CAN frame.  Returns the complete payload when the
    /// last frame arrives, otherwise null.
    /// </summary>
    public byte[]? Feed(uint pgn, byte src, byte[] frame)
    {
        if (frame.Length < 2) return null;

        byte seqFrame = frame[0];
        byte frameIdx = (byte)(seqFrame & 0x1F);
        byte seqNum   = (byte)((seqFrame >> 5) & 0x07);

        var key = (pgn, src);

        if (frameIdx == 0) // first frame
        {
            int totalLen = frame[1];
            var asm = new Assembly
            {
                Data          = new byte[totalLen],
                TotalLen      = totalLen,
                SeqNum        = seqNum,
                NextFrame     = 1,
                ReceivedBytes = 0
            };
            // bytes 2-7: first 6 data bytes
            int copy = Math.Min(6, totalLen);
            Array.Copy(frame, 2, asm.Data, 0, copy);
            asm.ReceivedBytes = copy;
            _assemblies[key] = asm;
            return copy >= totalLen ? asm.Data : null;
        }
        else // continuation frame
        {
            if (!_assemblies.TryGetValue(key, out var asm)) return null;
            if (asm.SeqNum != seqNum || asm.NextFrame != frameIdx)
            {
                _assemblies.TryRemove(key, out _);
                return null;
            }
            int offset = 6 + (frameIdx - 1) * 7;
            int remaining = asm.TotalLen - asm.ReceivedBytes;
            int copy = Math.Min(7, remaining);
            if (copy <= 0) return null;
            Array.Copy(frame, 1, asm.Data, offset, copy);
            asm.ReceivedBytes += copy;
            asm.NextFrame++;
            if (asm.ReceivedBytes >= asm.TotalLen)
            {
                _assemblies.TryRemove(key, out _);
                return asm.Data;
            }
            return null;
        }
    }

    public void Reset() => _assemblies.Clear();
}
