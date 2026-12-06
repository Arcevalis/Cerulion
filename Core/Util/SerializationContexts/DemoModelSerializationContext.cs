namespace Cerulion.Util.SerializationContexts
{
    using Cerulion.Maps.Shared;
    using Cerulion.Models;
    using Cerulion.Util.Configs.Components;
    using Cerulion.Util.RandomGenerators;
    using System.Text.Json.Serialization;

    [JsonSourceGenerationOptions(
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull | JsonIgnoreCondition.WhenWritingDefault,
        PropertyNameCaseInsensitive = true,
        IncludeFields = true)]
    [JsonSerializable(typeof(DemoModel), TypeInfoPropertyName = "DemoModel")]
    [JsonSerializable(typeof(SkillLevel), TypeInfoPropertyName = "SkillLevel")]
    [JsonSerializable(typeof(RngMethod), TypeInfoPropertyName = "RngMethod")]
    [JsonSerializable(typeof(WeaponSwitch), TypeInfoPropertyName = "WeaponSwitch" )]
    public partial class DemoModelSerializationContext : JsonSerializerContext
    {
    }
}
