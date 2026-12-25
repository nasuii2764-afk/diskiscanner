using System.Text.Json.Serialization;

namespace Diskiscanner.Scanning;

public sealed class DriveDiscExport
{
    [JsonPropertyName("순번")]
    public int Index { get; set; }

    [JsonPropertyName("이름")]
    public string Name { get; set; } = "";

    [JsonPropertyName("슬롯")]
    public int Slot { get; set; }

    [JsonPropertyName("슬롯추정")]
    public bool SlotInferred { get; set; }

    [JsonPropertyName("등급")]
    public string Rarity { get; set; } = "";

    [JsonPropertyName("레벨")]
    public int Level { get; set; }

    [JsonPropertyName("최대 레벨")]
    public int MaxLevel { get; set; }

    [JsonPropertyName("주옵션")]
    public Dictionary<string, object> MainStat { get; set; } = new();

    [JsonPropertyName("부옵션")]
    public List<Dictionary<string, object>> SubStats { get; set; } = new();

    [JsonIgnore]
    public string RawOcr { get; set; } = "";
}
