using Alias.Core.AspNetCore.Security;
using Microsoft.AspNetCore.Http;

namespace Alias.Core.Tests;

/// <summary>
/// AT-M1-16 unit (T04 item 6, code review round 2 L-4): <see cref="RequestCompanyScope.SetForSystemActor"/> scopes a system
/// actor's work only outside an HTTP request and only once; a user's request can never be re-scoped, even before its
/// company context is resolved.
/// </summary>
public sealed class RequestCompanyScopeTests
{
    [Fact(DisplayName = "AT-M1-16 unit L-4: SetForSystemActor is refused while an HTTP request is in flight, even without an active company")]
    public void RefusedInsideAnHttpRequest()
    {
        var accessor = new HttpContextAccessor { HttpContext = new DefaultHttpContext() };
        try
        {
            var scope = new RequestCompanyScope(new CompanyContext(), accessor);

            Assert.Throws<InvalidOperationException>(() => scope.SetForSystemActor(Guid.CreateVersion7()));
            Assert.Null(scope.CompanyId);
        }
        finally
        {
            accessor.HttpContext = null;
        }
    }

    [Fact(DisplayName = "AT-M1-16 unit L-4: outside an HTTP request SetForSystemActor scopes once; a second call and an empty id are refused")]
    public void SetOnceOutsideAnHttpRequest()
    {
        var company = Guid.CreateVersion7();
        var scope = new RequestCompanyScope(new CompanyContext(), new HttpContextAccessor());

        Assert.Throws<ArgumentException>(() => scope.SetForSystemActor(Guid.Empty));
        scope.SetForSystemActor(company);

        Assert.Equal(company, scope.CompanyId);
        Assert.Throws<InvalidOperationException>(() => scope.SetForSystemActor(Guid.CreateVersion7()));
        Assert.Equal(company, scope.CompanyId);
    }
}
