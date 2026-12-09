using LaLlamaDelBosque.Models;
using LaLlamaDelBosque.Utils;

namespace LaLlamaDelBosque.Services;

public static class CashAwardLinks
{
    public static string Key(int awardId, int order) => $"{awardId}:{order}";

    public static AwardModel ReadAwards() => JsonFile.ReadOrDefault("Awards", new AwardModel());

    public static IEnumerable<(CashRegisterClose Close, CashPrize Prize)> Payments()
    {
        var cash = JsonFile.ReadOrDefault("CashRegister", new CashRegisterModel());
        return cash.CashClosings.SelectMany(close => (close.Prizes ?? [])
            .Where(prize => prize.AwardKey is not null).Select(prize => (close, prize)));
    }
}

public record CashAwardOption(string Key, DateTime Date, string Description, string Number, double Total);
