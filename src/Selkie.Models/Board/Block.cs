namespace Selkie.Models.Board;

/// <summary>
/// Distinguishes outstanding prompts from terminal attempt outcomes.
/// </summary>
public enum Block { None, Question, Approval, Failure, Technical, Interrupted }
