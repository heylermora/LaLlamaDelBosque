using System.Globalization;

namespace LaLlamaDelBosque.Utils
{
    public static class MoneyExtensions
    {
        private static readonly NumberFormatInfo Colones = new()
        {
            NumberGroupSeparator = ".",
            NumberDecimalSeparator = ","
        };

        public static string ToCRC(this int value) => ((decimal)value).ToCRC();

        public static string ToCRC(this double value) => double.IsFinite(value)
            ? Format(Math.Abs(value).ToString("#,0.##", Colones), value < 0)
            : "₡0";

        public static string ToCRC(this decimal value) =>
            Format(Math.Abs(value).ToString("#,0.##", Colones), value < 0);

        public static string ToCRC(this string value) =>
            decimal.TryParse(value, out var amount) ? amount.ToCRC() : "₡0";

        private static string Format(string amount, bool negative)
        {
            if (amount.Length >= 2 && amount[^2] == ',')
                amount += "0";
            return (negative && amount != "0" ? "−₡" : "₡") + amount;
        }
    }
}
