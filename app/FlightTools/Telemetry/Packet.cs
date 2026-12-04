using System.Text.Json;
using System.Text.Json.Serialization;

namespace FlightTools.Telemetry;

// One packet from dcs/Scripts/FlightTools/FlightToolsExport.lua. Field names match the Lua on purpose, to keep packets small.

public sealed class Packet
{
    [JsonPropertyName("k")] public string K { get; set; } = "";
    [JsonPropertyName("v")] public int V { get; set; }
    [JsonPropertyName("t")] public double T { get; set; }
    [JsonPropertyName("ac")] public string? Ac { get; set; }
    [JsonPropertyName("pilot")] public string? Pilot { get; set; }
    [JsonPropertyName("mission")] public double? Mission { get; set; }

    // Mission name, theatre and file, from the Hooks script via the export script's "start" and "mission" packets.
    [JsonPropertyName("mn")] public string? MissionName { get; set; }
    [JsonPropertyName("map")] public string? Map { get; set; }
    [JsonPropertyName("mf")] public string? MissionFile { get; set; }

    [JsonPropertyName("lat")] public double? Lat { get; set; }
    [JsonPropertyName("lon")] public double? Lon { get; set; }
    [JsonPropertyName("alt")] public double? Alt { get; set; }
    [JsonPropertyName("hdg")] public double? Hdg { get; set; }
    [JsonPropertyName("pit")] public double? Pit { get; set; }
    [JsonPropertyName("bnk")] public double? Bnk { get; set; }
    [JsonPropertyName("ias")] public double? Ias { get; set; }
    [JsonPropertyName("tas")] public double? Tas { get; set; }
    [JsonPropertyName("agl")] public double? Agl { get; set; }
    [JsonPropertyName("vs")] public double? Vs { get; set; }
    [JsonPropertyName("gx")] public double? Gx { get; set; }
    [JsonPropertyName("gy")] public double? Gy { get; set; }
    [JsonPropertyName("gz")] public double? Gz { get; set; }
    [JsonPropertyName("gear")] public double? Gear { get; set; }
    [JsonPropertyName("fuel")] public double? Fuel { get; set; }
    [JsonPropertyName("fuelx")] public double? FuelExternal { get; set; }
    [JsonPropertyName("rpm")] public double? Rpm { get; set; }

    // Kill totals for the current mission, on "kills" packets (from the Hooks script via the export script).
    [JsonPropertyName("aa")] public int? Aa { get; set; }
    [JsonPropertyName("ag")] public int? Ag { get; set; }
    [JsonPropertyName("sim")] public long? Sim { get; set; }

    // Frame timing, once a second on "perf" packets: frames per second and frame times in milliseconds.
    [JsonPropertyName("fps")] public double? Fps { get; set; }
    [JsonPropertyName("ms")] public double? FrameMs { get; set; }
    [JsonPropertyName("p95")] public double? FrameP95 { get; set; }
    [JsonPropertyName("max")] public double? FrameMax { get; set; }
}

public static class PacketJson
{
    public static readonly JsonSerializerOptions Options = new()
    {
        NumberHandling = JsonNumberHandling.AllowReadingFromString,
        AllowTrailingCommas = true,
    };

    public static Packet? Parse(ReadOnlySpan<byte> bytes)
    {
        try { return JsonSerializer.Deserialize<Packet>(bytes, Options); }
        catch (JsonException) { return null; }
    }
}
