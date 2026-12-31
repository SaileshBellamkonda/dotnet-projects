namespace GoldBull.ContainerRuntimes.Models;

/// <summary>
/// Represents the failure to find a network.
/// </summary>
/// <remarks>
/// Initializes a new instance of the <see cref="DockerNetworkNotFoundException" /> class.
/// </remarks>
/// <param name="statusCode">The status code that matches the failure.</param>
/// <param name="responseBody">The text the runtime returned.</param>
[SuppressMessage("Design", "CA1032:Implement standard exception constructors", Justification = "A failure without its status code would be classified wrongly.")]
[PublicAPI]
public sealed class DockerNetworkNotFoundException(HttpStatusCode statusCode, string? responseBody) : DockerApiException(statusCode, responseBody)
{
}
