using Cerulion.World.Entities;

namespace Cerulion.World;

internal struct MoveLinkData
{
    public Entity Entity;
    public double Height;
    public bool CheckHeight;
    public bool Success;

    public void Init(Entity entity, double height, bool checkHeight)
    {
        Entity = entity;
        Height = height;
        CheckHeight = checkHeight;
        Success = true;
    }
}
