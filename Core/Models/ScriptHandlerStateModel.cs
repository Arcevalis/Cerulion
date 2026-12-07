namespace Cerulion.Models;

/// <summary>
/// The serialized script fields of one world event handler. A handler is a world
/// level class with one instance, so its state is stored once per save rather
/// than per entity.
/// </summary>
public class ScriptHandlerStateModel
{
    public string ClassName { get; set; } = string.Empty;
    public byte[] State { get; set; } = [];
}
