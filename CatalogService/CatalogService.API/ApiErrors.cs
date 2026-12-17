using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using ReWear;

public class ApiErrors : IAlwaysRunResultFilter
{
    public void OnResultExecuted(ResultExecutedContext context) { }
    public void OnResultExecuting(ResultExecutingContext context)
    {
        if (context.Result is not ObjectResult { Value: ProblemDetails p }) return;
        var status = p.Status ?? 500;
        var error = status switch
        {
            404 => Fault.Missing(),
            409 => Fault.Conflict("PRODUCT_UNAVAILABLE", "Товар недоступен для этой операции"),
            503 => Fault.Busy(),
            _ => Fault.Invalid(p is ValidationProblemDetails ? "Проверьте поля запроса" : p.Title ?? "Некорректный запрос")
        };
        context.Result = new ObjectResult(new { error = new
            { error.Code, error.Message, request_id = context.HttpContext.Response.Headers["X-Request-Id"].ToString() } })
            { StatusCode = error.Status };
    }
}
