using System.ComponentModel;
using System.Text.Json.Serialization;

namespace Moedim.ACA.Sessions.Models;

/// <summary>
/// Code input type.
/// </summary>
[Description("Code input type.")]
[JsonConverter(typeof(JsonStringEnumConverter<CodeInputType>))]
public enum CodeInputType
{
    /// <summary>
    /// Code is provided as a inline string.
    /// </summary>
    [Description("Code is provided as a inline string.")]
    Inline,

    /// <summary>
    /// Code is provided as a base64 encoded string.
    /// </summary>
    [Description("Code is provided as a base64 encoded string.")]
    InlineBase64,

    /// <summary>
    /// Code is provided as inline text.
    /// </summary>
    [Description("Code is provided as inline text.")]
    InlineText
}
