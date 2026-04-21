using System;
using AutopilotEmulator.N2K;

namespace AutopilotEmulator.Models;

public class AutopilotState
{
    public ushort Mode          { get; set; } = (ushort)PilotMode.Standby;
    public ushort Status        { get; set; } = (ushort)PilotStatus.None;
    public byte   LevelOfSvc    { get; set; } = 4;
    public ushort LockedHeading { get; set; } = 0;      // 1/10000 rad
    public ushort CurrentHeading{ get; set; } = 0;      // 1/10000 rad
    public ushort WindAngle     { get; set; } = 0xFFFF; // 1/10000 rad
    public byte   WindType      { get; set; } = 0;
    public ushort VesselHullType{ get; set; } = 0x5205;
    public bool   AutoTurnEnabled { get; set; } = true;
    public byte   CompassLinearisationProgress { get; set; } = 0;
    public byte   ResponseLevel { get; set; } = 1;
    public byte   ResponseMin   { get; set; } = 1;
    public byte   ResponseMax   { get; set; } = 9;
    public short  MaxCompassDeviation { get; set; } = 0;
    public ushort AutoTurnTimeout { get; set; } = 30;
    public uint   StatusBitmask { get; set; } = 0;
    public byte   SourceAddress { get; set; } = 0x23;   // default pilot CAN addr

    public string ModeString => ((PilotMode)Mode) switch
    {
        PilotMode.Standby        => "STANDBY",
        PilotMode.StandbyAlt     => "STANDBY (alt)",
        PilotMode.CalDockside    => "CAL DOCKSIDE",
        PilotMode.Wind           => "WIND VANE",
        PilotMode.TurnStandby    => "TURN (standby)",
        PilotMode.TurnAuto       => "TURN (auto)",
        PilotMode.TurnWind       => "TURN (wind)",
        PilotMode.Track          => "TRACK",
        PilotMode.AutoHeading    => "AUTO HEADING",
        PilotMode.Unknown        => "UNKNOWN",
        _                        => $"MODE 0x{Mode:X4}"
    };

    public string StatusString => ((PilotStatus)Status) switch
    {
        PilotStatus.None         => "—",
        PilotStatus.EngageAuto   => "Engage Auto",
        PilotStatus.EngageWind   => "Engage Wind",
        PilotStatus.NFU          => "NFU",
        PilotStatus.CalStep1     => "Cal Step 1",
        PilotStatus.CalStep2     => "Cal Step 2",
        PilotStatus.CalStep3     => "Cal Step 3",
        PilotStatus.Invalid      => "INVALID",
        _                        => $"STATUS 0x{Status:X4}"
    };

    public double LockedHeadingDeg
    {
        get => LockedHeading * (180.0 / Math.PI) / 10000.0;
        set => LockedHeading = (ushort)Math.Round(value * Math.PI / 180.0 * 10000.0);
    }

    public double CurrentHeadingDeg
    {
        get => CurrentHeading * (180.0 / Math.PI) / 10000.0;
        set => CurrentHeading = (ushort)Math.Round(value * Math.PI / 180.0 * 10000.0);
    }
}
