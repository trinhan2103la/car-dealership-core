using System;
using System.Collections.Generic;
using System.Linq;
using CarDealership.CoreService.Showrooms;
using FsCheck;
using FsCheck.Fluent;
using Shouldly;
using Xunit;
using Check = FsCheck.Check;
namespace CarDealership.CoreService.Leads;
/// <summary>
/// Task 7.16, 7.18 (Req 12.8, 12.12): che SĐT/email không lộ phần giữa; Showroom_Scope lọc danh sách đúng bằng hàm kiểm từng
/// Lead (danh sách và chi tiết dùng chung một luật).
/// </summary>
public class ContactMaskerAndScopeProperties
{
    private static Config Runs(int n) => Config.QuickThrowOnFailure.WithMaxTest(n);
    [Theory]
    [InlineData("+84912345678", "09xx xxx 678")]
    [InlineData("+84387654321", "03xx xxx 321")]
    [InlineData("", "")]
    [InlineData(null, "")]
    public void Phone_examples(string? normalized, string expected) => ContactMasker.MaskPhone(normalized).ShouldBe(expected);
    [Theory]
    [InlineData("an@example.com", "a***@example.com")]
    [InlineData("x@y.vn", "x***@y.vn")]
    [InlineData("noat", "***")]
    [InlineData("  ", null)]
    [InlineData(null, null)]
    public void Email_examples(string? email, string? expected) => ContactMasker.MaskEmail(email).ShouldBe(expected);
    [Fact]
    public void Masked_phone_keeps_head_and_tail_and_hides_the_middle_digits()
    {
        var digits = Gen.Elements("0123456789".ToCharArray()).ArrayOf(9).Select(a => new string(a));
        Prop.ForAll(digits.ToArbitrary(), d =>
        {
            var local = "0" + d;
            var masked = ContactMasker.MaskPhone("+84" + d);
            return masked.Length == 12
                   && masked.StartsWith(local[..2], StringComparison.Ordinal)
                   && masked.EndsWith(local[^3..], StringComparison.Ordinal)
                   && masked.Substring(2, 7) == "xx xxx ";
        }).Check(Runs(300));
    }
    [Fact]
    public void Masked_email_never_contains_the_local_part_after_its_first_char()
    {
        var local = Gen.Elements("abcdefghijklmnopqrstuvwxyz0123456789._".ToCharArray()).ArrayOf().Where(a => a.Length >= 2).Select(a => new string(a));
        Prop.ForAll(local.ToArbitrary(), l =>
        {
            var masked = ContactMasker.MaskEmail(l + "@example.com")!;
            return masked == $"{l[0]}***@example.com";
        }).Check(Runs(300));
    }
    [Fact]
    public void Scope_filter_on_a_query_matches_the_per_lead_visibility_check()
    {
        var showrooms = Enumerable.Range(0, 4).Select(_ => Guid.NewGuid()).ToArray();
        var showroomOrNull = Gen.Elements(showrooms.Cast<Guid?>().Append(null).ToArray());
        var leads = showroomOrNull.ArrayOf();
        var scopes = Gen.Elements(showrooms).ArrayOf().Select(a => a.Length == 0 ? null : (IReadOnlyList<Guid>)a.Distinct().ToList());
        Prop.ForAll(leads.ToArbitrary(), scopes.ToArbitrary(), (rooms, scope) =>
        {
            var all = rooms.Select(r => Lead.Create(Guid.NewGuid(), "LD-2612-ABC234", new LeadInput(LeadType.ShowroomContact, "Lê Chi", "0912345678", null, "Cho tôi hỏi giờ mở cửa", null, r, null), "+84912345678", DateTime.UtcNow, false)).ToList();
            var filtered = ShowroomScopeFilter.Apply(all.AsQueryable(), scope).ToList();
            var expected = all.Where(l => scope is null || l.ShowroomId is null || scope.Contains(l.ShowroomId.Value)).ToList();
            return filtered.SequenceEqual(expected) && all.All(l => ShowroomScopeFilter.IsVisible(l, scope) == expected.Contains(l));
        }).Check(Runs(200));
    }
}
