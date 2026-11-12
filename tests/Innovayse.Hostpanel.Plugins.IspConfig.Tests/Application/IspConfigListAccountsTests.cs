using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.Provisioning;
using Innovayse.Hostpanel.Plugins.IspConfig.Application;
using Innovayse.Hostpanel.Plugins.IspConfig.Tests.Support;

namespace Innovayse.Hostpanel.Plugins.IspConfig.Tests.Application;

/// <summary>
/// Listing accounts for reconciliation: pages of clients in number order, an account that vanished is skipped, and
/// refusals are answered.
/// </summary>
public sealed class IspConfigListAccountsTests
{
    /// <summary>The address of the login page every listed account carries.</summary>
    private const string LoginPage = "https://isp.example.test:8080/";

    /// <summary>Gets the harness the test runs on.</summary>
    private ProviderHarness Harness { get; } = new();

    /// <summary>Adds clients named <c>user000</c>, <c>user001</c> and so on to the panel.</summary>
    /// <param name="count">How many clients to add.</param>
    /// <returns>The clients, in the order they were added.</returns>
    private List<FakeClient> AddClients(int count)
    {
        return Enumerable.Range(0, count).Select(index => Harness.Panel.AddClient($"user{index:000}")).ToList();
    }

    /// <summary>Lists one page.</summary>
    /// <param name="cursor">The cursor of the page, or <see langword="null"/> for the first.</param>
    /// <returns>The page.</returns>
    private Task<PanelAccountListResult> ListAsync(string? cursor = null)
    {
        var context = new PanelListAccountsContext(ProviderHarness.Server(), cursor);
        return Harness.Provider.ListAccountsAsync(context, CancellationToken.None);
    }

    /// <summary>
    /// An account is listed with its user name, status, package name and the login page, and without a domain, which
    /// the listing does not read.
    /// </summary>
    [Fact]
    public async Task List_ReportsStatusPackageAndLoginPage()
    {
        Harness.Panel.AddClient("active01", packageId: 1);
        Harness.Panel.AddClient("locked01", packageId: 2, locked: true);

        var page = await ListAsync();

        Assert.Equal(PanelOperationOutcome.Succeeded, page.Outcome);
        Assert.Null(page.NextCursor);
        Assert.Equal(
            new[]
            {
                new PanelAccount("active01", null, PanelAccountStatus.Active, "starter", LoginPage),
                new PanelAccount("locked01", null, PanelAccountStatus.Suspended, "business", LoginPage),
            },
            page.Accounts.ToArray());
        Assert.Equal(0, Harness.Panel.OpenSessions);
    }

    /// <summary>A client on a template that is not in the list has no package name rather than a wrong one.</summary>
    [Fact]
    public async Task List_UnknownTemplate_HasNoPackageName()
    {
        Harness.Panel.AddClient("acme01", packageId: 77);

        var page = await ListAsync();

        Assert.Null(Assert.Single(page.Accounts).PackageName);
    }

    /// <summary>An empty panel is an empty last page.</summary>
    [Fact]
    public async Task List_EmptyPanel_IsAnEmptyLastPage()
    {
        var page = await ListAsync();

        Assert.Equal(PanelOperationOutcome.Succeeded, page.Outcome);
        Assert.Empty(page.Accounts);
        Assert.Null(page.NextCursor);
    }

    /// <summary>Pages hold 50 accounts, and the cursor is the number of the last client of the page.</summary>
    [Fact]
    public async Task List_Pages_AreFiftyAccountsEachWithACursor()
    {
        var first = AddClients(IspConfigProvisioningProvider.AccountsPerPage + 1);

        var page = await ListAsync();
        var rest = await ListAsync(page.NextCursor);

        Assert.Equal(IspConfigProvisioningProvider.AccountsPerPage, page.Accounts.Count);
        Assert.Equal(first[IspConfigProvisioningProvider.AccountsPerPage - 1].Id.ToString(), page.NextCursor);
        Assert.Equal(new[] { "user050" }, rest.Accounts.Select(account => account.ProvisioningRef).ToArray());
        Assert.Null(rest.NextCursor);
    }

    /// <summary>
    /// The cursor is a client number, so clients created or removed between two pages neither repeat nor hide one.
    /// </summary>
    [Fact]
    public async Task List_AccountsChangingBetweenPages_AreNeitherRepeatedNorSkipped()
    {
        var clients = AddClients(IspConfigProvisioningProvider.AccountsPerPage + 5);
        var first = await ListAsync();
        Harness.Panel.Clients.Remove(clients[0]);
        Harness.Panel.AddClient("newcomer01");

        var second = await ListAsync(first.NextCursor);

        var names = first.Accounts.Concat(second.Accounts).Select(account => account.ProvisioningRef).ToList();
        Assert.Equal(names.Count, names.Distinct().Count());
        Assert.Contains("newcomer01", names);
        Assert.Equal(IspConfigProvisioningProvider.AccountsPerPage + 5 + 1, names.Count);
    }

    /// <summary>
    /// An account that vanishes between the listing and its read is left out, and the page still answers.
    /// </summary>
    [Fact]
    public async Task List_AccountVanishedMeanwhile_IsSkipped()
    {
        Harness.Panel.AddClient("first01");
        var vanishing = Harness.Panel.AddClient("second01");
        Harness.Panel.AddClient("third01");
        var removed = false;
        Harness.Panel.OnRequest = method =>
        {
            if (method == "client_get" && !removed)
            {
                removed = true;
                Harness.Panel.Clients.Remove(vanishing);
            }
        };

        var page = await ListAsync();

        Assert.Equal(PanelOperationOutcome.Succeeded, page.Outcome);
        var names = page.Accounts.Select(account => account.ProvisioningRef).ToArray();
        Assert.Equal(new[] { "first01", "third01" }, names);
    }

    /// <summary>A remote user that may not list clients or templates is refused for access.</summary>
    /// <param name="method">The function the remote user may not call.</param>
    [Theory]
    [InlineData("client_get_all")]
    [InlineData("client_templates_get_all")]
    [InlineData("client_get")]
    public async Task List_PermissionDenied_IsRefusedForAccess(string method)
    {
        Harness.Panel.AddClient("acme01");
        Harness.Panel.Deny(method);

        var page = await ListAsync();

        Assert.Equal(PanelOperationOutcome.Refused, page.Outcome);
        Assert.Equal(PanelRefusalReason.AccessDenied, page.Reason);
        Assert.Empty(page.Accounts);
    }

    /// <summary>A cursor this plugin did not issue is a caller's mistake and is raised.</summary>
    /// <param name="cursor">The cursor.</param>
    [Theory]
    [InlineData("abc")]
    [InlineData("-1")]
    [InlineData("1.5")]
    public async Task List_ForeignCursor_Throws(string cursor)
    {
        await Assert.ThrowsAsync<ArgumentException>(() => ListAsync(cursor));
        Assert.Empty(Harness.Panel.Calls);
    }
}
