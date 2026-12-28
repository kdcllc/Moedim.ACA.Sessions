using System.ComponentModel;
using System.Text.Json.Serialization;

namespace Moedim.ACA.Sessions.Models;

/// <summary>
/// Code execution type.
/// </summary>
[Description("Code execution type.")]
[JsonConverter(typeof(JsonStringEnumConverter<CodeExecutionType>))]
public enum CodeExecutionType
{
    /// <summary>
    /// The request completes when the execution completes.
    /// </summary>
    [Description("The request completes when the execution completes.")]
    Synchronous,

    /// <summary>
    /// The request returns at once and the execution is polled.
    /// </summary>
    [Description("The request returns at once and the execution is polled.")]
    Asynchronous
}
