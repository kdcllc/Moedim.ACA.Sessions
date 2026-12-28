using Microsoft.Extensions.Logging;

namespace Moedim.ACA.Sessions.Agents;

internal sealed class CodeInterpreterPluginFactory(
    ICodeInterpreter codeInterpreter,
    ILogger<CodeInterpreterPlugin> logger) : ICodeInterpreterPluginFactory
{
    public CodeInterpreterPlugin Create(string sessionId) => new(codeInterpreter, logger, sessionId);
}
