using System.Linq;
using System.Text.RegularExpressions;
using FsCheck;
using FsCheck.Fluent;
using Xunit;
using Check = FsCheck.Check;

namespace CarDealership.CoreService.Phones;

/// <summary>
/// Property 4 (task 7.3, Req 5.2, 11.1), phía C#: 9 chữ số + tiền tố <c>0</c>/<c>84</c>/<c>+84</c>, chèn ngẫu nhiên dấu cách,
/// chấm, gạch nối → luôn ra <c>+84</c> + đúng 9 chữ số đó; idempotent; phần sau tiền tố không đúng 9 chữ số hoặc có ký tự lạ thì
/// bị từ chối. Cùng luật với <c>phone-normalizer.property.spec.ts</c> của BFF.
/// </summary>
public class PhoneNumberProperties
{
    private static Config Runs(int n) => Config.QuickThrowOnFailure.WithMaxTest(n);
    private static readonly Regex Shape = new(@"^(?:\+84|84|0)[0-9]{9}$");

    private static readonly Gen<string> Digits9 = Gen.Choose(0, 9).ArrayOf(9).Select(d => string.Concat(d));
    private static readonly Gen<string> Prefix = Gen.Elements("0", "84", "+84");
    private static readonly Gen<string> Separator = Gen.Elements("", " ", ".", "-", "  ", " - ");

    private static Gen<string> Sprinkle(string raw) =>
        Separator.ArrayOf(raw.Length + 1).Select(seps =>
            string.Concat(seps.Select((s, i) => s + (i < raw.Length ? raw[i].ToString() : ""))));

    [Fact]
    public void Valid_prefix_digits_and_any_separators_normalize_to_plus84_and_the_digits()
    {
        var arb = (from p in Prefix from d in Digits9 from input in Sprinkle(p + d) select (input, d)).ToArbitrary();
        Check.One(Runs(3000), Prop.ForAll(arb, x =>
            PhoneNumber.TryNormalize(x.input, out var n) && n == "+84" + x.d));
    }

    [Fact]
    public void Normalizing_is_idempotent()
    {
        var arb = Gen.OneOf(
            ArbMap.Default.GeneratorFor<string>().Where(s => s != null),
            from p in Prefix from d in Digits9 select p + d).ToArbitrary();
        Check.One(Runs(3000), Prop.ForAll(arb, input =>
            !PhoneNumber.TryNormalize(input, out var once)
            || (PhoneNumber.TryNormalize(once, out var twice) && twice == once)));
    }

    [Fact]
    public void Accepted_only_when_exactly_nine_digits_follow_the_prefix()
    {
        var arb = (from p in Prefix
                   from len in Gen.Choose(0, 15)
                   from d in Gen.Choose(0, 9).ArrayOf(len)
                   select p + string.Concat(d)).ToArbitrary();
        Check.One(Runs(3000), Prop.ForAll(arb, input => PhoneNumber.TryNormalize(input, out _) == Shape.IsMatch(input)));
    }

    [Fact]
    public void Characters_other_than_ascii_digits_and_separators_are_rejected()
    {
        var arb = (from p in Prefix
                   from d in Digits9
                   from ch in Gen.Elements("\t", "\n", "(", ")", "a", "٣", "/", "_", "+", "０")
                   from at in Gen.Choose(0, 9)
                   select p + d[..at] + ch + d[at..]).ToArbitrary();
        Check.One(Runs(2000), Prop.ForAll(arb, input => !PhoneNumber.TryNormalize(input, out _)));
    }
}
