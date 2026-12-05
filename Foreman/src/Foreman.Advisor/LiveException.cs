namespace Foreman.Advisor;

/// <summary>The running game could not be read; the message says why and what to do.</summary>
public sealed class LiveException(string message) : Exception(message);
