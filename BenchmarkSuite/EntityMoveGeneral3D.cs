using BenchmarkDotNet.Attributes;
using Cerulion.Tests.Unit.GameAction;
using Cerulion.World.Entities;
using Cerulion.World.Impl.SinglePlayer;
using System;
using System.Collections.Generic;

namespace BenchmarkSuite;

public class EntityMoveGeneral3D
{
    private readonly SinglePlayerWorld World;
    private readonly List<Entity> Monsters = new(8192);

    public EntityMoveGeneral3D()
    {
        World = WorldAllocator.LoadMap("Resources/cerulion-castle.zip", "cerulion-castle.wad", "MAP01", Guid.NewGuid().ToString(), (world) =>
        {
            foreach (var entity in world.GetMonstersNoCloset())
            {
                entity.SetTarget(world.Player);
                entity.SetMoveDirection(Entity.MoveDir.South);
                Monsters.Add(entity);
            }
        });
    }

    [Benchmark]
    public void SetNewChaseDirection()
    {
        for (int i = 0; i < 26; i++)
        {
            foreach (var entity in Monsters)
                entity.SetNewChaseDirection();
        }
    }
}