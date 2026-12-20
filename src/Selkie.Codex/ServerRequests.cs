using System.Text.Json.Nodes;
using Selkie.Abstractions;
using Selkie.Models.Board;

namespace Selkie.Codex;

/// <summary>
/// Translates supported requests into human interactions and explicit protocol replies.
/// </summary>
internal static class ServerRequests
{
    internal static async Task<object> RespondAsync(Attempt attempt, string method, JsonNode data)
    {
        if (attempt.ReadOnly && method.EndsWith("/requestApproval", StringComparison.Ordinal))
            throw new InvalidOperationException("A read-only role cannot request additional permissions.");
        switch (method)
        {
            case "item/commandExecution/requestApproval":
            case "item/fileChange/requestApproval":
                var operation = data["command"]?.ToString() ?? data["grantRoot"]?.ToString() ?? method;
                var decision = await attempt.Ask(Block.Approval, $"{operation}\n{data["reason"]}\n\n{data}");
                return new { decision = decision.Approved == true ? "accept" : "decline" };
            case "item/permissions/requestApproval":
                var permissions = data["permissions"] ?? throw new InvalidDataException("Missing permissions.");
                var grant = await attempt.Ask(Block.Approval, $"Grant for this turn?\n{data}");
                return new { permissions = grant.Approved == true ? permissions : new JsonObject(), scope = "turn" };
            case "item/tool/requestUserInput":
                if (data["questions"] is not JsonArray { Count: > 0 } questions)
                    throw new InvalidDataException("Missing input questions.");
                var answers = new Dictionary<string, object>();
                foreach (var question in questions)
                {
                    if (question == null || string.IsNullOrWhiteSpace(question["question"]?.ToString()) ||
                        string.IsNullOrWhiteSpace(question["id"]?.ToString()))
                        throw new InvalidDataException("Incomplete input question.");
                    if (question["isSecret"]?.GetValue<bool>() == true)
                        throw new InvalidOperationException("Secret input is unsupported in saved transcripts.");
                    var options = question["options"]?.AsArray().Select(o => $"{o!["label"]} — {o["description"]}");
                    var prompt = $"{question["header"]}\n{question["question"]}\n{string.Join("\n", options ?? [])}";
                    var answer = await attempt.Ask(Block.Question, prompt);
                    answers.Add(question["id"]!.ToString(), new { answers = new[] { answer.Text } });
                }
                return new { answers };
            default:
                throw new NotSupportedException($"Unsupported Codex request: {method}. No access granted.");
        }
    }
}
