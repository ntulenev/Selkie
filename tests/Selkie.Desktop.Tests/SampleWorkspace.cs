using Selkie.Abstractions;
using Selkie.Models.Board;
using Selkie.Models.Projects;
using Selkie.Presentation;

namespace Selkie.Desktop.Tests;

internal sealed class SampleWorkspace : IModelCatalog, IDesktopActions, ICodingAgent, IRepositoryProbe, IBoardWorker
{
    public Task<T> RunAsync<T>(Func<T> operation) => Task.FromResult(operation());
    public Task<IReadOnlyList<AgentModel>> ListAsync(CancellationToken token) =>
        Task.FromResult<IReadOnlyList<AgentModel>>([
            new("gpt-5.4", "GPT-5.4", ["low", "medium", "high", "xhigh"], "medium", true),
            new("other", "Other model", ["low", "high"], "low", false)
        ]);

    public string PickRepository() => @"C:\work\Northwind";
    public string[] Picked { get; set; } = [];
    public IReadOnlyList<string> PickFiles() => Picked;
    public bool ConfirmDeletion(string title) => AllowDeletion;
    public bool AllowDeletion { get; set; }
    public void ReportError(string message) => throw new InvalidOperationException(message);
    public bool Exists(RepositoryPath path) => true;

    public async Task<string> ExecuteAsync(Attempt attempt, CancellationToken token)
    {
        if (attempt.RequireVerdict) return """{"passed":true,"summary":"Checks passed"}""";
        if (attempt.AnalysisOnly && attempt.Profile != null)
        {
            attempt.Thread("northwind-idea");
            if (attempt.Item.Title.Contains("Return a JSON array only"))
                return """
                    [
                      {"title":"Expose cached exchange rates","description":"Read ECB reference rates into a shared snapshot.",
                       "criteria":"A timeout preserves the last good rates. Tests cover a missing currency.",
                       "instructions":"Use a hosted worker and inject the clock. Refresh hourly.",
                       "priority":"High","workflow":"Implement and review"},
                      {"title":"Show converted order totals","description":"Add a currency selector to order details.",
                       "criteria":"The original amount is unchanged. Show the quote date.",
                       "instructions":"Read the cached snapshot without calling the feed.","dependsOn":[1]},
                      {"title":"Check the offline experience","description":"Exercise the last known rates.",
                       "criteria":"The screen shows the last update time during an outage.","dependsOn":[2]}
                    ]
                    """;
            return attempt.Conversation == null
                ? "Should orders use the **latest available rate** or preserve the rate from the purchase date?"
                : "I suggest an **hourly background refresh** and an in-memory cache. Keep the original order total " +
                  "and show the converted value beside it. If the feed goes offline, keep the last good quote and " +
                  "display its date.\n\nWe can leave historical rates out of this prototype.";
        }
        if (attempt.ReadOnly)
            return """
                [
                  {"title":"Add a filter","description":"Support date ranges.","priority":"High"},
                  {"title":"Document date ranges","description":"Include two examples.","dependsOn":[1]}
                ]
                """;
        if (attempt.Project.Name == "Harbor API")
        {
            await Task.Delay(Timeout.Infinite, token);
            return "";
        }
        if (attempt.Item.Title == Migration)
        {
            var resumed = attempt.Item.FollowUp != null;
            var context = new EventContext
            {
                ThreadId = "northwind-sample-01", TurnId = resumed ? "second" : "first", Resumed = resumed,
                Kind = EventKind.Usage,
                Total = resumed
                    ? new TokenCounts { Input = 1540, Cached = 512, Output = 320, Reasoning = 120, Total = 1860 }
                    : new TokenCounts { Input = 1024, Cached = 256, Output = 206, Reasoning = 80, Total = 1230 }
            };
            attempt.Progress!("Usage", "Codex usage received", context);
            attempt.Limits!([new RateWindow { Minutes = 300, UsedPercent = 18 },
                new RateWindow { Minutes = 10080, UsedPercent = 31 }]);
        }
        if (attempt.Item.FollowUp != null)
            return """
                Added a **regression test** for duplicate addresses. All nine tests passed.

                ```csharp
                await Assert.ThrowsAsync<DbUpdateException>(() => context.SaveChangesAsync());
                ```
                """;
        if (attempt.Item.Title != Migration)
        {
            if (attempt.Item.Title == "Refresh carrier rates")
                throw new TurnFailedException("The sample carrier feed is unavailable.");
            return "Completed the requested change. All tests passed.";
        }

        attempt.Thread("northwind-sample-01");
        attempt.Log("Agent", "Checking the query plan before changing the schema.");
        attempt.Log("Command", "EXPLAIN QUERY PLAN SELECT Id FROM Customers WHERE Email = ?");
        attempt.Log("Output", "SCAN Customers");
        attempt.Log("Files", "add Migrations/IndexCustomerEmail.cs");
        attempt.Log("Agent", "Added a unique index to the customer lookup.");
        attempt.Log("Command", "dotnet test --filter CustomerLookup");
        attempt.Log("Output", "Passed 8 tests in 1.4 seconds.");
        await Request.Task.WaitAsync(token);
        var decision = await attempt.Ask(Block.Approval,
            "Apply the index to the local Northwind test database?\n\ndotnet ef database update --context TestDb");
        if (decision.Approved != true) throw new InvalidOperationException("Request declined.");
        attempt.Log("Command", "Migration applied to the local test database.");
        attempt.Log("Command", "EXPLAIN QUERY PLAN SELECT Id FROM Customers WHERE Email = ?");
        attempt.Log("Output", "SEARCH Customers USING COVERING INDEX IX_Customers_Email (Email=?)");
        const string result = "The query plan now uses IX_Customers_Email. All eight lookup tests passed, " +
            "including the duplicate email case.";
        attempt.Log("Agent", result);
        return result;
    }

    internal TaskCompletionSource Request { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    internal const string Migration = "Index customer email";
}
