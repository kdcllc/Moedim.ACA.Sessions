using Moedim.ACA.Sessions;
using Moedim.ACA.Sessions.Example;
using Moedim.ACA.Sessions.Models;

internal sealed partial class Main(
    IServiceProvider serviceProvider,
    ICodeInterpreter codeInterpreter,
    IHostApplicationLifetime applicationLifetime,
    IConfiguration configuration,
    ILogger<Main> logger) : IMain
{
    private readonly ILogger<Main> _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    private readonly IServiceProvider _serviceProvider = serviceProvider;
    private readonly ICodeInterpreter _codeInterpreter = codeInterpreter ?? throw new ArgumentNullException(nameof(codeInterpreter));
    private readonly IHostApplicationLifetime _applicationLifetime = applicationLifetime ?? throw new ArgumentNullException(nameof(applicationLifetime));

    public IConfiguration Configuration { get; set; } = configuration ?? throw new ArgumentNullException(nameof(configuration));

    public async Task<int> RunAsync()
    {
        _logger.LogInformation("Main executed");

        // use this token for stopping the services
        _applicationLifetime.ApplicationStopping.ThrowIfCancellationRequested();

        var cancellationToken = _applicationLifetime.ApplicationStopping;

        var sessionId = Guid.NewGuid().ToString();

        await RunAgentAsync(cancellationToken);

        await RunMcpAgentAsync(cancellationToken);

        // await HelloWorldAsync(sessionId, cancellationToken);

        // await CreatePythonDeps(sessionId, cancellationToken);

        // await UploadFileAsync(sessionId, cancellationToken);

        // await ListFilesAsync(sessionId, cancellationToken);

        // await DownloadFileAsync(sessionId, cancellationToken);
        return 0;
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Agent response: {Response}")]
    private static partial void LogAgentResponse(ILogger logger, string response);

    [LoggerMessage(Level = LogLevel.Information, Message = "Skipping the MCP agent: set AcaMcp:Endpoint and AcaMcp:ApiKey to enable it")]
    private static partial void LogMcpSkipped(ILogger logger);

    [LoggerMessage(Level = LogLevel.Information, Message = "Files in session {SessionId}: {FileList}")]
    private static partial void LogFiles(ILogger logger, string sessionId, string fileList);

    [LoggerMessage(Level = LogLevel.Information, Message = "Downloading installed_packages.json from session {SessionId}")]
    private static partial void LogDownloading(ILogger logger, string sessionId);

    [LoggerMessage(Level = LogLevel.Information, Message = "Downloaded file content: {FileContent}")]
    private static partial void LogDownloaded(ILogger logger, string fileContent);

    [LoggerMessage(Level = LogLevel.Information, Message = "Uploading file {LocalFilePath} to session {SessionId}")]
    private static partial void LogUploading(ILogger logger, string localFilePath, string sessionId);

    [LoggerMessage(Level = LogLevel.Information, Message = "Uploaded file {FullPath}")]
    private static partial void LogUploaded(ILogger logger, string fullPath);

    [LoggerMessage(Level = LogLevel.Information, Message = "Executing {Name} code in session {SessionId}")]
    private static partial void LogExecuting(ILogger logger, string name, string sessionId);

    [LoggerMessage(Level = LogLevel.Information, Message = "Execution result for {Name} code: {Result}")]
    private static partial void LogExecuted(ILogger logger, string name, CodeExecutionResult result);

    private async Task RunAgentAsync(CancellationToken cancellationToken)
    {
        var agent = _serviceProvider.GetRequiredService<CodeAgent>();
        var userInput = "Write a Python function that returns the Fibonacci sequence up to n. and only return a result of the execution of the code";
        var response = await agent.ExecuteCodeAsync(userInput, cancellationToken);

        if (_logger.IsEnabled(LogLevel.Information))
        {
            var text = response.ToString();
            LogAgentResponse(_logger, text);
        }
    }

    private async Task RunMcpAgentAsync(CancellationToken cancellationToken)
    {
        if (!McpCodeAgent.IsConfigured(Configuration))
        {
            LogMcpSkipped(_logger);
            return;
        }

        await using var agent = await McpCodeAgent.CreateAsync(_serviceProvider, cancellationToken);
        var userInput = "Use Python to compute the first 10 Fibonacci numbers and only return the result of the execution";
        var response = await agent.ExecuteCodeAsync(userInput, cancellationToken);

        if (_logger.IsEnabled(LogLevel.Information))
        {
            var text = response.ToString();
            LogAgentResponse(_logger, text);
        }
    }

    private async Task ListFilesAsync(string sessionId, CancellationToken cancellationToken)
    {
        var fileList = await _codeInterpreter.ListFilesAsync(sessionId, cancellationToken);
        if (_logger.IsEnabled(LogLevel.Information))
        {
            var names = string.Join(", ", fileList.Select(f => f.Name));
            LogFiles(_logger, sessionId, names);
        }
    }

    private async Task DownloadFileAsync(string sessionId, CancellationToken cancellationToken)
    {
        LogDownloading(_logger, sessionId);
        var downloadedFile = await _codeInterpreter.DownloadFileAsync(
            new FileDownloadRequest
            {
                SessionId = sessionId,
                RemoteFileName = "installed_packages.json"
            },
            cancellationToken);

        var fileContent = System.Text.Encoding.UTF8.GetString(downloadedFile.FileContents);
        LogDownloaded(_logger, fileContent);
    }

    private async Task UploadFileAsync(string sessionId, CancellationToken cancellationToken)
    {
        // upload a file
        var localFilePath = "README.md";
        LogUploading(_logger, localFilePath, sessionId);
        var fileUploadContent = await File.ReadAllBytesAsync(localFilePath, cancellationToken);
        var uploadResult = await _codeInterpreter.UploadFileAsync(
            new FileUploadRequest
            {
                SessionId = sessionId,
                FileName = Path.GetFileName(localFilePath),
                FileContent = fileUploadContent
            },
            cancellationToken);

        LogUploaded(_logger, uploadResult.FileMetadata.FullPath);
    }

    private async Task CreatePythonDeps(string sessionId, CancellationToken cancellationToken)
    {
        var getInstalledPackagesRequest = new CodeExecutionRequest
        {
            SessionId = sessionId,
            Code = "import pkg_resources\nimport json\nimport os\n\n# Define output path\noutput_path = \"/mnt/data/installed_packages.json\"\n\n# Ensure directory exists (helpful if the folder might not exist yet)\nos.makedirs(os.path.dirname(output_path), exist_ok=True)\n\n# Gather package information\npackages = [\n    {\"name\": d.project_name, \"version\": d.version}\n    for d in pkg_resources.working_set\n]\n\n# Save to JSON\nwith open(output_path, \"w\") as f:\n    json.dump(packages, f, indent=4)\n\nprint(f\"Package information saved to {output_path}\")",
            SanitizeInput = true
        };

        LogExecuting(_logger, "List All Installed Packages", sessionId);
        var listPackagesResult = await _codeInterpreter.ExecuteAsync(getInstalledPackagesRequest, cancellationToken);
        LogExecuted(_logger, "List All Installed Packages", listPackagesResult);
    }

    private async Task HelloWorldAsync(string sessionId, CancellationToken cancellationToken)
    {
        var helloWorldRequest = new CodeExecutionRequest
        {
            SessionId = sessionId,
            Code = "print('Hello, World!')",
            SanitizeInput = true
        };

        LogExecuting(_logger, "Hello World", sessionId);
        var result = await _codeInterpreter.ExecuteAsync(helloWorldRequest, cancellationToken);
        LogExecuted(_logger, "Hello World", result);
    }
}
