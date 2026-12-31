namespace GoldBull.ContainerRuntimes.Models;

/// <summary>
/// Represents the failure to find a container.
/// </summary>
/// <remarks>
/// Initializes a new instance of the <see cref="DockerContainerNotFoundException" /> class.
/// </remarks>
/// <param name="statusCode">The status code that matches the failure.</param>
/// <param name="responseBody">The text the runtime returned.</param>
[SuppressMessage("Design", "CA1032:Implement standard exception constructors", Justification = "A failure without its status code would be classified wrongly.")]
[PublicAPI]
public sealed class DockerContainerNotFoundException(HttpStatusCode statusCode, string? responseBody) : DockerApiException(statusCode, responseBody)
{
}
