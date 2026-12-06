using BenchmarkDotNet.Attributes;
using Cerulion.Tests.Unit.GameAction;
using Cerulion.World.Entities;
using Cerulion.World.Entities.Definition.States;
using Cerulion.World.Impl.SinglePlayer;
using System;
using System.Collections.Generic;

namespace BenchmarkSuite;

public class EntityOnEntityCollisionWithMissile
{
    private readonly SinglePlayerWorld World;
    private readonly List<Entity> Monsters = new(8192);

    public EntityOnEntityCollisionWithMissile()
    {
        World = WorldAllocator.LoadMap("Resources/1024enemies.zip", "1024enemies.wad", "MAP01", Guid.NewGuid().ToString(), (world) =>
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
        for (int i = 0; i < 100; i++)
        {
            foreach (var entity in Monsters)
            {
                EntityActionFunctions.A_TroopAttack(entity);
                entity.SetNewChaseDirection();
            }
        }
    }
}