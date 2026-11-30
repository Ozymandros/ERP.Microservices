using FluentAssertions;
using MyApp.Crm.Domain.Accounts;
using MyApp.Crm.Domain.Activities;
using MyApp.Crm.Domain.Leads;
using MyApp.Crm.Domain.Opportunities;
using MyApp.Shared.Domain.Pagination;
using Xunit;

namespace MyApp.Crm.Domain.Tests;

public class CrmQuerySpecTests
{
    [Fact]
    public void ActivityQuerySpec_StatusAndSearch_Filter()
    {
        var customerId = Guid.NewGuid();
        var activities = new List<Activity>
        {
            new(Guid.NewGuid(), "Call client", ActivityType.Call, DateTimeOffset.UtcNow, "alice", customerId: customerId),
            new(Guid.NewGuid(), "Send proposal", ActivityType.Email, DateTimeOffset.UtcNow, "bob", leadId: Guid.NewGuid())
        }.AsQueryable();

        var spec = new ActivityQuerySpec(new QuerySpec
        {
            Filters = new Dictionary<string, string>
            {
                { nameof(Activity.CustomerId), customerId.ToString() },
                { nameof(Activity.Type), "Call" }
            },
            SearchTerm = "client"
        });

        var result = spec.ApplyFilters(activities).ToList();

        result.Should().ContainSingle(a => a.Subject == "Call client");
    }

    [Fact]
    public void LeadQuerySpec_StatusAndOwner_Filter()
    {
        var leads = new List<Lead>
        {
            new(Guid.NewGuid(), "Enterprise deal", "alice", "Web"),
            new(Guid.NewGuid(), "Partner referral", "bob", "Partner")
        }.AsQueryable();

        var spec = new LeadQuerySpec(new QuerySpec
        {
            Filters = new Dictionary<string, string>
            {
                { nameof(Lead.OwnerUsername), "alice" },
                { nameof(Lead.Status), "New" }
            }
        });

        var result = spec.ApplyFilters(leads).ToList();

        result.Should().ContainSingle(l => l.Title == "Enterprise deal");
    }

    [Fact]
    public void LeadQuerySpec_SearchTerm_MatchesContactEmail()
    {
        var lead = new Lead(Guid.NewGuid(), "Inbound", "alice");
        lead.UpdateDetails("Inbound", null, null, "buyer@contoso.com", null);

        var spec = new LeadQuerySpec(new QuerySpec { SearchTerm = "buyer@" });

        var result = spec.ApplyFilters(new List<Lead> { lead }.AsQueryable()).ToList();

        result.Should().ContainSingle();
    }

    [Fact]
    public void AccountQuerySpec_NameAndCustomerId_Filter()
    {
        var customerId = Guid.NewGuid();
        var accounts = new List<Account>
        {
            new(Guid.NewGuid(), customerId, "Contoso EU", "alice"),
            new(Guid.NewGuid(), Guid.NewGuid(), "Fabrikam", "bob")
        }.AsQueryable();

        var spec = new AccountQuerySpec(new QuerySpec
        {
            Filters = new Dictionary<string, string>
            {
                { "customerid", customerId.ToString() },
                { "name", "Contoso" }
            }
        });

        var result = spec.ApplyFilters(accounts).ToList();

        result.Should().ContainSingle(a => a.CustomerId == customerId);
    }

    [Fact]
    public void AccountQuerySpec_SearchTerm_MatchesName()
    {
        var accounts = new List<Account>
        {
            new(Guid.NewGuid(), Guid.NewGuid(), "Globex", "owner")
        }.AsQueryable();

        var spec = new AccountQuerySpec(new QuerySpec { SearchTerm = "Glob" });

        var result = spec.ApplyFilters(accounts).ToList();

        result.Should().ContainSingle(a => a.Name == "Globex");
    }

    [Fact]
    public void OpportunityQuerySpec_StageAndCustomer_Filter()
    {
        var customerId = Guid.NewGuid();
        var won = new Opportunity(Guid.NewGuid(), customerId, "Upgrade", "alice");
        won.MarkWon();
        var open = new Opportunity(Guid.NewGuid(), Guid.NewGuid(), "Pilot", "bob");

        var opportunities = new List<Opportunity> { won, open }.AsQueryable();
        var spec = new OpportunityQuerySpec(new QuerySpec
        {
            Filters = new Dictionary<string, string>
            {
                { nameof(Opportunity.CustomerId), customerId.ToString() },
                { nameof(Opportunity.Stage), "Won" }
            }
        });

        var result = spec.ApplyFilters(opportunities).ToList();

        result.Should().ContainSingle(o => o.Name == "Upgrade");
    }

    [Fact]
    public void OpportunityQuerySpec_OwnerAndSearch_Filter()
    {
        var opportunities = new List<Opportunity>
        {
            new(Guid.NewGuid(), Guid.NewGuid(), "Cloud Migration", "alice"),
            new(Guid.NewGuid(), Guid.NewGuid(), "Hardware Refresh", "bob")
        }.AsQueryable();

        var spec = new OpportunityQuerySpec(new QuerySpec
        {
            Filters = new Dictionary<string, string> { { nameof(Opportunity.OwnerUsername), "alice" } },
            SearchTerm = "Cloud"
        });

        var result = spec.ApplyFilters(opportunities).ToList();

        result.Should().ContainSingle(o => o.Name == "Cloud Migration");
    }
}