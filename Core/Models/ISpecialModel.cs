using Cerulion.World;
using Cerulion.World.Special;
using System.Text.Json.Serialization;

namespace Cerulion.Models;

[JsonConverter(typeof(SpecialModelConverter))]
public interface ISpecialModel
{
    ISpecial? ToWorldSpecial(IWorld world);
}
