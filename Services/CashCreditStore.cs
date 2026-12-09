using LaLlamaDelBosque.Models;
using LaLlamaDelBosque.Utils;
using Microsoft.AspNetCore.Mvc.Filters;

namespace LaLlamaDelBosque.Services;

// Cash closings and credit writes share the same lock and file once a prize offsets a debt.
public sealed class CashCreditTransactionAttribute : Attribute, IAsyncResourceFilter
{
    internal static readonly SemaphoreSlim Gate = new(1);

    public async Task OnResourceExecutionAsync(ResourceExecutingContext context, ResourceExecutionDelegate next)
    {
        await Gate.WaitAsync(context.HttpContext.RequestAborted);
        try
        {
            await next();
        }
        finally
        {
            Gate.Release();
        }
    }
}

public static class CashCreditStore
{
    public static CreditModel ReadCredits(CashRegisterModel? cash = null)
    {
        cash ??= JsonFile.ReadOrDefault("CashRegister", new CashRegisterModel());
        return cash.Credits ?? JsonFile.ReadOrDefault("Credits", new CreditModel());
    }

    public static void WriteCredits(CreditModel credits)
    {
        var cash = JsonFile.ReadOrDefault("CashRegister", new CashRegisterModel());
        if(cash.Credits is null)
        {
            JsonFile.WriteAtomically("Credits", credits);
            return;
        }
        cash.Credits = credits;
        JsonFile.WriteAtomically("CashRegister", cash);
    }
}
