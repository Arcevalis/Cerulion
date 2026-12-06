using Cerulion.Util.Container;
using System;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Cerulion.Util.SerializationContexts
{
    using Cerulion.Models;
    using System.Text.Json.Serialization;

    [JsonSourceGenerationOptions(
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull | JsonIgnoreCondition.WhenWritingDefault,
        PropertyNameCaseInsensitive = true,
        IncludeFields = true
    )]
    [JsonSerializable(typeof(SaveGameModel), TypeInfoPropertyName = "SaveGameModel")]
    public partial class SaveGameModelSerializationContext : JsonSerializerContext
    { }
}