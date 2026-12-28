namespace Moedim.ACA.Sessions.Agents;

/// <summary>
/// Creates <see cref="CodeInterpreterPlugin"/> instances bound to a session.
/// </summary>
public interface ICodeInterpreterPluginFactory
{
    /// <summary>
    /// Creates a plugin whose tools run in the given session.
    /// </summary>
    /// <param name="sessionId">The session identifier, chosen by the host.</param>
    /// <returns>The plugin.</returns>
    /// <exception cref="ArgumentException">The session identifier is not valid.</exception>
    CodeInterpreterPlugin Create(string sessionId);
}
