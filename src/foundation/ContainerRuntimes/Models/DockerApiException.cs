namespace GoldBull.ContainerRuntimes.Models;

/// <summary>
/// Represents a failure that the container runtime reports.
/// </summary>
/// <remarks>
/// The command line runtimes report no status code, so the status is derived from what they print.
/// </remarks>
/// <remarks>
/// Initializes a new instance of the <see cref="DockerApiException" /> class.
/// </remarks>
/// <param name="statusCode">The status code that matches the failure.</param>
/// <param name="responseBody">The text the runtime returned.</param>
[SuppressMessage("Design", "CA1032:Implement standard exception constructors", Justification = "A failure without its status code would be classified wrongly.")]
[SuppressMessage("Roslynator", "RCS1194:Implement exception constructors", Justification = "A failure without its status code would be classified wrongly.")]
[PublicAPI]
public class DockerApiException(HttpStatusCode statusCode, string? responseBody) : Exception($"Docker API responded with status code={statusCode}, response={responseBody}")
{
	/// <summary>
	/// Gets the status code that matches the failure.
	/// </summary>
	/// <value>The status code.</value>
	public HttpStatusCode StatusCode { get; } = statusCode;

	/// <summary>
	/// Gets the text the runtime returned.
	/// </summary>
	/// <value>The text, which may contain sensitive information.</value>
	public string? ResponseBody { get; } = responseBody;
}
