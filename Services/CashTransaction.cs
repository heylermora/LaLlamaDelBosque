using Microsoft.AspNetCore.Mvc.Filters;

namespace LaLlamaDelBosque.Services;

public sealed class CashTransactionAttribute : Attribute, IAsyncResourceFilter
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
