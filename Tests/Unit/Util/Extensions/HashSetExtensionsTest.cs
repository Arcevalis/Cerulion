using System.Collections.Generic;
using FluentAssertions;
using Cerulion.Util.Extensions;
using Xunit;

namespace Cerulion.Tests.Unit.Util.Extensions;

public class HashSetExtensions
{
    [Fact(DisplayName = "Check if a hash set is empty")]
    public void CheckEmptySet()
    {
        HashSet<int> set = new();
        set.Empty().Should().BeTrue();

        set.Add(1);
        set.Empty().Should().BeFalse();
    }
}
