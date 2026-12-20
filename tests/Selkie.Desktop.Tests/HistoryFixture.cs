using System.Diagnostics;
using System.Text;
using Xunit;

namespace Selkie.Desktop.Tests;

internal static class HistoryFixture
{
    internal static void Initialize(string path)
    {
        Run(path, "", "init", "--initial-branch=main", "--template=");
        var stream = new StringBuilder();
        void Commit(int number, string branch, string title, int parent, string file, string content, int merge = 0)
        {
            var name = branch == "main" ? "Alex Morgan" : "Jules Chen";
            stream.Append($"commit refs/heads/{branch}\nmark :{number}\n");
            stream.Append($"committer {name} <demo@example.invalid> {1777500000 + number * 36000} +0000\n");
            stream.Append($"data {title.Length}\n{title}\n");
            if (parent > 0) stream.Append($"from :{parent}\n");
            if (merge > 0) stream.Append($"merge :{merge}\n");
            stream.Append($"M 100644 inline {file}\ndata {content.Length}\n{content}\n\n");
        }

        const string main = "main";
        const string orders = "feature/orders";
        const string rates = "feature/currency";
        const string tests = "feature/quotes";
        const string prices = "src/Orders/OrderPricing.cs";
        const string initial = "public sealed class OrderPricing\n{\n    public decimal Total(Order order)\n" +
            "    {\n        return order.Subtotal;\n    }\n}\n";
        const string converted = "public sealed class OrderPricing(IRates rates)\n{\n" +
            "    public decimal Total(Order order, string currency)\n    {\n" +
            "        var quote = rates.GetQuote(currency);\n" +
            "        return decimal.Round(order.Subtotal * quote, 2);\n    }\n}\n";
        const string check = "tests/Orders/OrderPricingTests.cs";
        Commit(1, main, "Seed the order catalog", 0, "README.md", "# Northwind\n");
        Commit(2, orders, "Calculate order subtotals", 1, prices, initial);
        Commit(3, main, "Document the development setup", 1, "README.md", "# Northwind\nRun dotnet test.\n");
        Commit(4, main, "Merge the order pricing service", 3, prices, initial, 2);
        Commit(5, rates, "Define the exchange rate contract", 4, "src/Rates/IRates.cs", "interface IRates {}\n");
        Commit(6, main, "Index customer email addresses", 4, "src/Customer.cs", "// Unique email index\n");
        Commit(7, rates, "Cache the latest available rates", 5, "src/Rates/RateCache.cs", "class RateCache {}\n");
        Commit(8, main, "Expose the currency feed", 6, "src/Rates/RateCache.cs", "class RateCache {}\n", 7);
        Commit(9, tests, "Cover missing currency quotes", 8, check, "// Missing quotes\n");
        Commit(10, main, "Add order search filters", 8, "src/Orders/Search.cs", "class Search {}\n");
        Commit(11, tests, "Convert totals using cached quotes", 9, prices, converted);
        stream.Append("commit refs/heads/main\nmark :12\ncommitter Alex Morgan <demo@example.invalid> 1778000000 +0000\n");
        const string title = "Merge local currency totals";
        stream.Append($"data {title.Length}\n{title}\nfrom :10\nmerge :11\n");
        stream.Append($"M 100644 inline {prices}\ndata {converted.Length}\n{converted}\n");
        stream.Append($"M 100644 inline {check}\ndata 17\n// Missing quotes\n\n");
        stream.Append("reset refs/tags/v1.0.0\nfrom :8\n\ndone\n");
        Run(path, stream.ToString(), "fast-import", "--quiet");
        Run(path, "", "read-tree", "HEAD");
        Run(path, "", "checkout-index", "-a");
    }

    private static void Run(string path, string input, params string[] arguments)
    {
        var info = new ProcessStartInfo("git")
        {
            WorkingDirectory = path, UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardInput = true, RedirectStandardError = true, StandardInputEncoding = new UTF8Encoding(false)
        };
        foreach (var key in info.Environment.Keys.Where(k => k.StartsWith("GIT_")).ToArray())
            info.Environment.Remove(key);
        foreach (var arg in arguments) info.ArgumentList.Add(arg);
        using var git = Process.Start(info)!;
        git.StandardInput.Write(input);
        git.StandardInput.Close();
        var error = git.StandardError.ReadToEnd();
        git.WaitForExit();
        Assert.True(git.ExitCode == 0, error);
    }
}
