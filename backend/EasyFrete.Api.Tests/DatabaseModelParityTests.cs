using EasyFrete.Api.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;

namespace EasyFrete.Api.Tests;

[TestFixture]
public sealed class DatabaseModelParityTests
{
    private TestWebApplicationFactory _factory = null!;

    [SetUp]
    public void SetUp()
    {
        _factory = new TestWebApplicationFactory();
        using var _ = _factory.CreateClient();
    }

    [TearDown]
    public void TearDown()
    {
        _factory.Dispose();
    }

    [Test]
    public void EfCoreModel_HasNoPendingModelChangesAgainstSnapshot()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        Assert.That(db.Database.HasPendingModelChanges(), Is.False,
            "EF Core model must match existing migrations and AppDbContextModelSnapshot without pending changes.");
    }
}
