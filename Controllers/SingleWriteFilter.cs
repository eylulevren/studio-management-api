using Microsoft.AspNetCore.Mvc.Filters;

namespace StudioManagement.Controllers;

// [Armanio] Ekleme, düzenleme ve silme istekleri sırayla işlenir. Servisler önce kontrol edip sonra yazar
// ("bu adda salon var mı?" → ekle); iki istek aynı anda gelirse ikisi de kontrolü geçip mükerrer kayıt açabilirdi.
// Okuma (GET) istekleri beklemez. Kilit tek API süreci içindir; API birden çok kopya çalıştırılırsa yetmez.
public class SingleWriteFilter : IAsyncActionFilter
{
    private static readonly SemaphoreSlim gate = new(1, 1);

    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        if (HttpMethods.IsGet(context.HttpContext.Request.Method)) { await next(); return; }
        await gate.WaitAsync(context.HttpContext.RequestAborted);
        try { await next(); }
        finally { gate.Release(); }
    }
}
