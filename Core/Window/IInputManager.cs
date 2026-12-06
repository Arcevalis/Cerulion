using System;
using Cerulion.Geometry.Vectors;
using Cerulion.Util.Container;
using Cerulion.Window.Input;

namespace Cerulion.Window;

/// <summary>
/// Manages input from some source.
/// </summary>
public interface IInputManager
{
    Vec2I MouseMove { get; }
    Vec2I MousePosition { get; set; }
    public int Scroll { get; }
    public ReadOnlySpan<char> TypedCharacters { get; }
    public IGameControlAdapter? AnalogAdapter { get; }
    bool IsKeyDown(Key key);
    bool IsKeyPrevDown(Key key);
    bool IsKeyHeldDown(Key key);
    bool IsKeyPressed(Key key);
    bool HasAnyKeyPressed();
    bool HasAnyKeyDown();
    void Clear();
    void ClearMouse();
    void ProcessedKeys();
    void ProcessedMouseMovement();
    bool IsKeyContinuousHold(Key key);
    void GetPressedKeys(DynamicArray<Key> pressedKeys);
    IConsumableInput Poll(bool pollKeys);
}
