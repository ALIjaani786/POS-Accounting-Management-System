using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using PosAccounting.Domain.Common;

namespace PosAccounting.Web.Infrastructure;

/// <summary>
/// Turns business rule violations into a friendly message on the previous page instead of an error page.
/// Unexpected exceptions still go to the global error handler and are logged.
/// </summary>
public class BusinessRuleExceptionFilter : IExceptionFilter
{
    private readonly ITempDataDictionaryFactory _tempData;
    public BusinessRuleExceptionFilter(ITempDataDictionaryFactory tempData) => _tempData = tempData;

    public void OnException(ExceptionContext context)
    {
        if (context.Exception is not BusinessRuleException ex) return;
        var http = context.HttpContext;
        if (http.Request.Headers.Accept.ToString().Contains("application/json"))
        {
            context.Result = new BadRequestObjectResult(new { error = ex.Message });
        }
        else
        {
            _tempData.GetTempData(http)["Error"] = ex.Message;
            var referer = http.Request.Headers.Referer.ToString();
            context.Result = new RedirectResult(string.IsNullOrEmpty(referer) ? "/" : referer);
        }
        context.ExceptionHandled = true;
    }
}
