// Generated native field/preset data; no native LOC credit.
using static HCDE.Client.VmReverb1423Slice;
using Environment = HCDE.Client.VmReverb1423Slice.Environment;
namespace HCDE.Client;
internal static class VmReverbCatalog1423Data
{
    internal static readonly Field[] Fields = [
        new("Environment", 0, 25, ValueKind.Integer, 0),
        new("EnvironmentSize", 1000, 100000, ValueKind.Float, 0),
        new("EnvironmentDiffusion", 0, 1000, ValueKind.Float, 0),
        new("Room", -10000, 0, ValueKind.Integer, 0),
        new("RoomHF", -10000, 0, ValueKind.Integer, 0),
        new("RoomLF", -10000, 0, ValueKind.Integer, 0),
        new("DecayTime", 100, 20000, ValueKind.Float, 0),
        new("DecayHFRatio", 100, 2000, ValueKind.Float, 0),
        new("DecayLFRatio", 100, 2000, ValueKind.Float, 0),
        new("Reflections", -10000, 1000, ValueKind.Integer, 0),
        new("ReflectionsDelay", 0, 300, ValueKind.Float, 0),
        new("ReflectionsPanX", -2000000, 2000000, ValueKind.Float, 0),
        new("ReflectionsPanY", -2000000, 2000000, ValueKind.Float, 0),
        new("ReflectionsPanZ", -2000000, 2000000, ValueKind.Float, 0),
        new("Reverb", -10000, 2000, ValueKind.Integer, 0),
        new("ReverbDelay", 0, 100, ValueKind.Float, 0),
        new("ReverbPanX", -2000000, 2000000, ValueKind.Float, 0),
        new("ReverbPanY", -2000000, 2000000, ValueKind.Float, 0),
        new("ReverbPanZ", -2000000, 2000000, ValueKind.Float, 0),
        new("EchoTime", 75, 250, ValueKind.Float, 0),
        new("EchoDepth", 0, 1000, ValueKind.Float, 0),
        new("ModulationTime", 40, 4000, ValueKind.Float, 0),
        new("ModulationDepth", 0, 1000, ValueKind.Float, 0),
        new("AirAbsorptionHF", -100000, 0, ValueKind.Float, 0),
        new("HFReference", 1000000, 20000000, ValueKind.Float, 0),
        new("LFReference", 20000, 1000000, ValueKind.Float, 0),
        new("RoomRolloffFactor", 0, 10000, ValueKind.Float, 0),
        new("Diffusion", 0, 100000, ValueKind.Float, 0),
        new("Density", 0, 100000, ValueKind.Float, 0),
        new("bReflectionsScale", 0, 0, ValueKind.Flag, 1),
        new("bReflectionsDelayScale", 0, 0, ValueKind.Flag, 2),
        new("bDecayTimeScale", 0, 0, ValueKind.Flag, 0),
        new("bDecayHFLimit", 0, 0, ValueKind.Flag, 5),
        new("bReverbScale", 0, 0, ValueKind.Flag, 3),
        new("bReverbDelayScale", 0, 0, ValueKind.Flag, 4),
        new("bEchoTimeScale", 0, 0, ValueKind.Flag, 6),
        new("bModulationTimeScale", 0, 0, ValueKind.Flag, 7),
    ];
    private static Environment Preset(string name, int id, bool water, uint flags, int[] ints, float[] floats)
    {
        var properties = new Properties { Flags = flags };
        var integer = 0; var single = 0;
        for (var i = 0; i < Fields.Length; i++)
        {
            if (Fields[i].Kind == ValueKind.Integer) properties.SetInteger(i, ints[integer++]);
            else if (Fields[i].Kind == ValueKind.Float) properties.SetFloat(i, floats[single++]);
        }
        return new(name, id, true, properties, water);
    }
    internal static (Environment Off, Environment[] Defaults) Create()
    {
        var n_DSPWater = Preset("DSP Water", 65535, true, 831u, [0, -10000, -10000, 0, -2602, 200], [7.5f, 1.00f, 1.00f, 1.00f, 1.0f, 0.007f, 0.0f, 0.0f, 0.0f, 0.011f, 0.0f, 0.0f, 0.0f, 0.250f, 0.00f, 0.25f, 0.000f, -5.0f, 5000.0f, 250.0f, 0.0f, 0.0f, 0.0f]);
        var n_HCDEDoomsdayCinematic = Preset("HCDE Doomsday Cinematic", 6658, false, 63u, [8, -800, -700, 0, -1200, 640], [45.0f, 0.70f, 3.60f, 0.62f, 1.0f, 0.031f, 0.0f, 0.0f, 0.0f, 0.039f, 0.0f, 0.0f, 0.0f, 0.250f, 0.04f, 0.62f, 0.110f, -5.0f, 5000.0f, 250.0f, 0.0f, 100.0f, 100.0f]);
        var n_HCDEDoomsdayCave = Preset("HCDE Doomsday Cave", 6657, false, 63u, [8, -900, -900, 0, -1400, 520], [26.0f, 0.75f, 2.95f, 0.70f, 1.0f, 0.024f, 0.0f, 0.0f, 0.0f, 0.032f, 0.0f, 0.0f, 0.0f, 0.250f, 0.03f, 0.48f, 0.090f, -5.0f, 5000.0f, 250.0f, 0.0f, 100.0f, 100.0f]);
        var n_HCDEDoomsdayRoom = Preset("HCDE Doomsday Room", 6656, false, 63u, [3, -950, -500, 0, -1700, 320], [14.0f, 0.78f, 2.15f, 0.82f, 1.0f, 0.017f, 0.0f, 0.0f, 0.0f, 0.024f, 0.0f, 0.0f, 0.0f, 0.250f, 0.02f, 0.36f, 0.070f, -5.0f, 5000.0f, 250.0f, 0.0f, 100.0f, 100.0f]);
        var n_Psychotic = Preset("Psychotic", 6400, false, 31u, [25, -1000, -151, 0, -626, 774], [1.0f, 0.50f, 7.56f, 0.91f, 1.0f, 0.020f, 0.0f, 0.0f, 0.0f, 0.030f, 0.0f, 0.0f, 0.0f, 0.250f, 0.00f, 4.00f, 1.000f, -5.0f, 5000.0f, 250.0f, 0.0f, 100.0f, 100.0f]);
        var n_Dizzy = Preset("Dizzy", 6144, false, 31u, [24, -1000, -400, 0, -1713, -613], [1.8f, 0.60f, 17.23f, 0.56f, 1.0f, 0.020f, 0.0f, 0.0f, 0.0f, 0.030f, 0.0f, 0.0f, 0.0f, 0.250f, 1.00f, 0.81f, 0.310f, -5.0f, 5000.0f, 250.0f, 0.0f, 100.0f, 100.0f]);
        var n_Drugged = Preset("Drugged", 5888, false, 31u, [23, -1000, 0, 0, -115, 985], [1.9f, 0.50f, 8.39f, 1.39f, 1.0f, 0.002f, 0.0f, 0.0f, 0.0f, 0.030f, 0.0f, 0.0f, 0.0f, 0.250f, 0.00f, 0.25f, 1.000f, -5.0f, 5000.0f, 250.0f, 0.0f, 100.0f, 100.0f]);
        var n_Underwater = Preset("Underwater", 5632, false, 63u, [22, -1000, -4000, 0, -449, 1700], [1.8f, 1.00f, 1.49f, 0.10f, 1.0f, 0.007f, 0.0f, 0.0f, 0.0f, 0.011f, 0.0f, 0.0f, 0.0f, 0.250f, 0.00f, 1.18f, 0.348f, -5.0f, 5000.0f, 250.0f, 0.0f, 100.0f, 100.0f]);
        var n_SewerPipe3 = Preset("Sewer Pipe 3", 5379, false, 63u, [21, -1000, -1000, 0, 200, 1023], [1.7f, 0.80f, 1.54f, 0.14f, 1.0f, 0.014f, 0.0f, 0.0f, 0.0f, 0.021f, 0.0f, 0.0f, 0.0f, 0.250f, 0.00f, 0.25f, 0.000f, -5.0f, 5000.0f, 250.0f, 0.0f, 80.0f, 60.0f]);
        var n_SewerPipe2 = Preset("Sewer Pipe 2", 5378, false, 63u, [21, -1000, -1000, 0, 229, 1023], [1.7f, 0.80f, 1.81f, 0.14f, 1.0f, 0.014f, 0.0f, 0.0f, 0.0f, 0.021f, 0.0f, 0.0f, 0.0f, 0.250f, 0.00f, 0.25f, 0.000f, -5.0f, 5000.0f, 250.0f, 0.0f, 80.0f, 60.0f]);
        var n_SewerPipe = Preset("Sewer Pipe", 5376, false, 63u, [21, -1000, -1000, 0, 429, 1023], [1.7f, 0.80f, 2.81f, 0.14f, 1.0f, 0.014f, 0.0f, 0.0f, 0.0f, 0.021f, 0.0f, 0.0f, 0.0f, 0.250f, 0.00f, 0.25f, 0.000f, -5.0f, 5000.0f, 250.0f, 0.0f, 80.0f, 60.0f]);
        var n_ParkingLot = Preset("Parking Lot", 5120, false, 31u, [20, -1000, 0, 0, -1363, -1153], [8.3f, 1.00f, 1.65f, 1.50f, 1.0f, 0.008f, 0.0f, 0.0f, 0.0f, 0.012f, 0.0f, 0.0f, 0.0f, 0.250f, 0.00f, 0.25f, 0.000f, -5.0f, 5000.0f, 250.0f, 0.0f, 100.0f, 100.0f]);
        var n_Plain = Preset("Plain", 4864, false, 63u, [19, -1000, -2000, 0, -2466, -1926], [42.5f, 0.21f, 1.49f, 0.50f, 1.0f, 0.179f, 0.0f, 0.0f, 0.0f, 0.100f, 0.0f, 0.0f, 0.0f, 0.250f, 1.00f, 0.25f, 0.000f, -5.0f, 5000.0f, 250.0f, 0.0f, 21.0f, 100.0f]);
        var n_Quarry = Preset("Quarry", 4608, false, 63u, [18, -1000, -1000, 0, -10000, 500], [17.5f, 1.00f, 1.49f, 0.83f, 1.0f, 0.061f, 0.0f, 0.0f, 0.0f, 0.025f, 0.0f, 0.0f, 0.0f, 0.125f, 0.70f, 0.25f, 0.000f, -5.0f, 5000.0f, 250.0f, 0.0f, 100.0f, 100.0f]);
        var n_Mountains = Preset("Mountains", 4352, false, 31u, [17, -1000, -2500, 0, -2780, -1434], [100.0f, 0.27f, 1.49f, 0.21f, 1.0f, 0.300f, 0.0f, 0.0f, 0.0f, 0.100f, 0.0f, 0.0f, 0.0f, 0.250f, 1.00f, 0.25f, 0.000f, -5.0f, 5000.0f, 250.0f, 0.0f, 27.0f, 100.0f]);
        var n_City = Preset("City", 4096, false, 63u, [16, -1000, -800, 0, -2273, -1691], [7.5f, 0.50f, 1.49f, 0.67f, 1.0f, 0.007f, 0.0f, 0.0f, 0.0f, 0.011f, 0.0f, 0.0f, 0.0f, 0.250f, 0.00f, 0.25f, 0.000f, -5.0f, 5000.0f, 250.0f, 0.0f, 50.0f, 100.0f]);
        var n_Forest = Preset("Forest", 3840, false, 63u, [15, -1000, -3300, 0, -2560, -229], [38.0f, 0.30f, 1.49f, 0.54f, 1.0f, 0.162f, 0.0f, 0.0f, 0.0f, 0.088f, 0.0f, 0.0f, 0.0f, 0.125f, 1.00f, 0.25f, 0.000f, -5.0f, 5000.0f, 250.0f, 0.0f, 79.0f, 100.0f]);
        var n_Alley = Preset("Alley", 3584, false, 63u, [14, -1000, -270, 0, -1204, -4], [7.5f, 0.30f, 1.49f, 0.86f, 1.0f, 0.007f, 0.0f, 0.0f, 0.0f, 0.011f, 0.0f, 0.0f, 0.0f, 0.125f, 0.95f, 0.25f, 0.000f, -5.0f, 5000.0f, 250.0f, 0.0f, 100.0f, 100.0f]);
        var n_StoneCorridor = Preset("Stone Corridor", 3328, false, 63u, [13, -1000, -237, 0, -1214, 395], [13.5f, 1.00f, 2.70f, 0.79f, 1.0f, 0.013f, 0.0f, 0.0f, 0.0f, 0.020f, 0.0f, 0.0f, 0.0f, 0.250f, 0.00f, 0.25f, 0.000f, -5.0f, 5000.0f, 250.0f, 0.0f, 100.0f, 100.0f]);
        var n_Hallway = Preset("Hallway", 3072, false, 63u, [12, -1000, -300, 0, -1219, 441], [1.8f, 1.00f, 1.49f, 0.59f, 1.0f, 0.007f, 0.0f, 0.0f, 0.0f, 0.011f, 0.0f, 0.0f, 0.0f, 0.250f, 0.00f, 0.25f, 0.000f, -5.0f, 5000.0f, 250.0f, 0.0f, 100.0f, 100.0f]);
        var n_CarpettedHallway = Preset("Carpetted Hallway", 2816, false, 63u, [11, -1000, -4000, 0, -1831, -1630], [1.9f, 1.00f, 0.30f, 0.10f, 1.0f, 0.002f, 0.0f, 0.0f, 0.0f, 0.030f, 0.0f, 0.0f, 0.0f, 0.250f, 0.00f, 0.25f, 0.000f, -5.0f, 5000.0f, 250.0f, 0.0f, 100.0f, 100.0f]);
        var n_Hangar = Preset("Hangar", 2560, false, 63u, [10, -1000, -1000, 0, -602, 198], [50.3f, 1.00f, 10.05f, 0.23f, 1.0f, 0.020f, 0.0f, 0.0f, 0.0f, 0.030f, 0.0f, 0.0f, 0.0f, 0.250f, 0.00f, 0.25f, 0.000f, -5.0f, 5000.0f, 250.0f, 0.0f, 100.0f, 100.0f]);
        var n_Arena = Preset("Arena", 2304, false, 63u, [9, -1000, -698, 0, -1166, 16], [36.2f, 1.00f, 7.24f, 0.33f, 1.0f, 0.020f, 0.0f, 0.0f, 0.0f, 0.030f, 0.0f, 0.0f, 0.0f, 0.250f, 0.00f, 0.25f, 0.000f, -5.0f, 5000.0f, 250.0f, 0.0f, 100.0f, 100.0f]);
        var n_Cave = Preset("Cave", 2048, false, 31u, [8, -1000, 0, 0, -602, -302], [14.6f, 1.00f, 2.91f, 1.30f, 1.0f, 0.015f, 0.0f, 0.0f, 0.0f, 0.022f, 0.0f, 0.0f, 0.0f, 0.250f, 0.00f, 0.25f, 0.000f, -5.0f, 5000.0f, 250.0f, 0.0f, 100.0f, 100.0f]);
        var n_ConcertHall = Preset("Concert Hall", 1792, false, 63u, [7, -1000, -500, 0, -1230, -2], [19.6f, 1.00f, 3.92f, 0.70f, 1.0f, 0.020f, 0.0f, 0.0f, 0.0f, 0.029f, 0.0f, 0.0f, 0.0f, 0.250f, 0.00f, 0.25f, 0.000f, -5.0f, 5000.0f, 250.0f, 0.0f, 100.0f, 100.0f]);
        var n_Auditorium = Preset("Auditorium", 1536, false, 63u, [6, -1000, -476, 0, -789, -289], [21.6f, 1.00f, 4.32f, 0.59f, 1.0f, 0.020f, 0.0f, 0.0f, 0.0f, 0.030f, 0.0f, 0.0f, 0.0f, 0.250f, 0.00f, 0.25f, 0.000f, -5.0f, 5000.0f, 250.0f, 0.0f, 100.0f, 100.0f]);
        var n_StoneRoom = Preset("Stone Room", 1280, false, 63u, [5, -1000, -300, 0, -711, 83], [11.6f, 1.00f, 2.31f, 0.64f, 1.0f, 0.012f, 0.0f, 0.0f, 0.0f, 0.017f, 0.0f, 0.0f, 0.0f, 0.250f, 0.00f, 0.25f, 0.000f, -5.0f, 5000.0f, 250.0f, 0.0f, 100.0f, 100.0f]);
        var n_LivingRoom = Preset("Living Room", 1024, false, 63u, [4, -1000, -6000, 0, -1376, -1104], [2.5f, 1.00f, 0.50f, 0.10f, 1.0f, 0.003f, 0.0f, 0.0f, 0.0f, 0.004f, 0.0f, 0.0f, 0.0f, 0.250f, 0.00f, 0.25f, 0.000f, -5.0f, 5000.0f, 250.0f, 0.0f, 100.0f, 100.0f]);
        var n_Bathroom = Preset("Bathroom", 768, false, 63u, [3, -1000, -1200, 0, -370, 1030], [1.4f, 1.00f, 1.49f, 0.54f, 1.0f, 0.007f, 0.0f, 0.0f, 0.0f, 0.011f, 0.0f, 0.0f, 0.0f, 0.250f, 0.00f, 0.25f, 0.000f, -5.0f, 5000.0f, 250.0f, 0.0f, 100.0f, 60.0f]);
        var n_Room = Preset("Room", 512, false, 63u, [2, -1000, -454, 0, -1646, 53], [1.9f, 1.00f, 0.40f, 0.83f, 1.0f, 0.002f, 0.0f, 0.0f, 0.0f, 0.003f, 0.0f, 0.0f, 0.0f, 0.250f, 0.00f, 0.25f, 0.000f, -5.0f, 5000.0f, 250.0f, 0.0f, 100.0f, 100.0f]);
        var n_PaddedCell = Preset("Padded Cell", 256, false, 63u, [1, -1000, -6000, 0, -1204, 207], [1.4f, 1.00f, 0.17f, 0.10f, 1.0f, 0.001f, 0.0f, 0.0f, 0.0f, 0.002f, 0.0f, 0.0f, 0.0f, 0.250f, 0.00f, 0.25f, 0.000f, -5.0f, 5000.0f, 250.0f, 0.0f, 100.0f, 100.0f]);
        var n_Generic = Preset("Generic", 1, false, 63u, [0, -1000, -100, 0, -2602, 200], [7.5f, 1.00f, 1.49f, 0.83f, 1.0f, 0.007f, 0.0f, 0.0f, 0.0f, 0.011f, 0.0f, 0.0f, 0.0f, 0.250f, 0.00f, 0.25f, 0.000f, -5.0f, 5000.0f, 250.0f, 0.0f, 100.0f, 100.0f]);
        var n_Off = Preset("Off", 0, false, 831u, [0, -10000, -10000, 0, -2602, 200], [7.5f, 1.00f, 1.00f, 1.00f, 1.0f, 0.007f, 0.0f, 0.0f, 0.0f, 0.011f, 0.0f, 0.0f, 0.0f, 0.250f, 0.00f, 0.25f, 0.000f, -5.0f, 5000.0f, 250.0f, 0.0f, 0.0f, 0.0f]);
        n_HCDEDoomsdayCinematic.Next = n_DSPWater;
        n_HCDEDoomsdayCave.Next = n_HCDEDoomsdayCinematic;
        n_HCDEDoomsdayRoom.Next = n_HCDEDoomsdayCave;
        n_Psychotic.Next = n_HCDEDoomsdayRoom;
        n_Dizzy.Next = n_Psychotic;
        n_Drugged.Next = n_Dizzy;
        n_Underwater.Next = n_Drugged;
        n_SewerPipe3.Next = n_Underwater;
        n_SewerPipe2.Next = n_SewerPipe3;
        n_SewerPipe.Next = n_SewerPipe2;
        n_ParkingLot.Next = n_SewerPipe;
        n_Plain.Next = n_ParkingLot;
        n_Quarry.Next = n_Plain;
        n_Mountains.Next = n_Quarry;
        n_City.Next = n_Mountains;
        n_Forest.Next = n_City;
        n_Alley.Next = n_Forest;
        n_StoneCorridor.Next = n_Alley;
        n_Hallway.Next = n_StoneCorridor;
        n_CarpettedHallway.Next = n_Hallway;
        n_Hangar.Next = n_CarpettedHallway;
        n_Arena.Next = n_Hangar;
        n_Cave.Next = n_Arena;
        n_ConcertHall.Next = n_Cave;
        n_Auditorium.Next = n_ConcertHall;
        n_StoneRoom.Next = n_Auditorium;
        n_LivingRoom.Next = n_StoneRoom;
        n_Bathroom.Next = n_LivingRoom;
        n_Room.Next = n_Bathroom;
        n_PaddedCell.Next = n_Room;
        n_Generic.Next = n_PaddedCell;
        n_Off.Next = n_Generic;
        return (n_Off, [n_Off, n_PaddedCell, n_Room, n_Bathroom, n_LivingRoom, n_StoneRoom, n_Auditorium, n_ConcertHall, n_Cave, n_Arena, n_Hangar, n_CarpettedHallway, n_Hallway, n_StoneCorridor, n_Alley, n_Forest, n_City, n_Mountains, n_Quarry, n_Plain, n_ParkingLot, n_SewerPipe, n_Underwater, n_Drugged, n_Dizzy, n_Psychotic]);
    }
}
