using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using Shouldly;
using Xunit;

namespace CarDealership.CoreService.Leads;

public class ReferenceCodeTests
{
    [Fact]
    public void Code_has_the_expected_shape_and_is_unique_enough()
    {
        var now = new DateTime(2026, 11, 26, 9, 12, 4, DateTimeKind.Utc);
        var seen = new HashSet<string>();
        for (var i = 0; i < 2000; i++)
        {
            var code = ReferenceCodeGenerator.Generate(now);
            Regex.IsMatch(code, "^LD-2611-[ABCDEFGHJKMNPQRSTUVWXYZ23456789]{6}$").ShouldBeTrue(code);
            code.Length.ShouldBeLessThanOrEqualTo(LeadConsts.ReferenceCodeMaxLength);
            seen.Add(code);
        }

        seen.Count.ShouldBeGreaterThan(1990);
    }
}