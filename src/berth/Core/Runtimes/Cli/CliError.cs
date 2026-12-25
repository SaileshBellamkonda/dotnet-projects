#nullable enable

using System.Globalization;
using System.Net;
using System.Text.RegularExpressions;

namespace GoldBull.Berth.Runtimes.Cli;

/// <summary>
/// Turns a failed command into the library's exception types. The commands report no status code, so it is read from what
/// <c>docker</c>, <c>nerdctl</c> and <c>wslc</c> print.
/// </summary>
internal static partial class CliError
{
	private const RegexOptions Options = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;

	/// <summary>
	/// Returns the result of a command that succeeded, and throws for one that failed.
	/// </summary>
	/// <param name="result">The result of the command.</param>
	/// <param name="resource">The kind of resource the command addressed.</param>
	/// <returns>The given result.</returns>
	/// <exception cref="Models.DockerApiException">The command exited with another code than zero.</exception>
	public static CliResult EnsureSuccess(this CliResult result, CliResource resource)
		=> result.ExitCode == 0 ? result : throw ToException(resource, result);

	/// <summary>
	/// Creates the exception that describes a failed command.
	/// </summary>
	/// <param name="resource">The kind of resource the command addressed.</param>
	/// <param name="result">The result of the command.</param>
	/// <returns>The exception. An unknown message gets <see cref="HttpStatusCode.BadRequest" />, which is never retried.</returns>
	public static Models.DockerApiException ToException(CliResource resource, CliResult result)
	{
		string message = result.ErrorText.Trim();

		if (message.Length == 0)
		{
			message = result.OutputText.Trim();
		}

		if (message.Length == 0)
		{
			message = string.Create(CultureInfo.InvariantCulture, $"The command exited with code {result.ExitCode}.");
		}

		// The command names the engine or registry it failed on, with the credentials of its URL.
		message = UrlUser().Replace(message, string.Empty);

		// A registry that refuses the request also says that the repository may not exist.
		if (Refused().IsMatch(message))
		{
			return new Models.DockerApiException(HttpStatusCode.Unauthorized, message);
		}

		// The specific messages come first: creating a container can fail for a missing image or network.
		if (MissingNetwork().IsMatch(message))
		{
			return new Models.DockerNetworkNotFoundException(HttpStatusCode.NotFound, message);
		}

		if (MissingImage().IsMatch(message))
		{
			return new Models.DockerImageNotFoundException(HttpStatusCode.NotFound, message);
		}

		if (MissingContainer().IsMatch(message))
		{
			return new Models.DockerContainerNotFoundException(HttpStatusCode.NotFound, message);
		}

		if (MissingVolume().IsMatch(message))
		{
			return new Models.DockerApiException(HttpStatusCode.NotFound, message);
		}

		if (MissingFile().IsMatch(message))
		{
			return new Models.DockerApiException(HttpStatusCode.NotFound, message);
		}

		if (MissingObject().IsMatch(message))
		{
			return resource switch
			{
				CliResource.Container => new Models.DockerContainerNotFoundException(HttpStatusCode.NotFound, message),
				CliResource.Image => new Models.DockerImageNotFoundException(HttpStatusCode.NotFound, message),
				CliResource.Network => new Models.DockerNetworkNotFoundException(HttpStatusCode.NotFound, message),
				_ => new Models.DockerApiException(HttpStatusCode.NotFound, message),
			};
		}

		return new Models.DockerApiException(GetStatusCode(message), message);
	}

	private static HttpStatusCode GetStatusCode(string message)
	{
		if (Conflict().IsMatch(message))
		{
			return HttpStatusCode.Conflict;
		}

		if (TooManyRequests().IsMatch(message))
		{
			return HttpStatusCode.TooManyRequests;
		}

		if (Unauthorized().IsMatch(message))
		{
			return HttpStatusCode.Unauthorized;
		}

		if (Unavailable().IsMatch(message))
		{
			return HttpStatusCode.ServiceUnavailable;
		}

		if (Forbidden().IsMatch(message))
		{
			return HttpStatusCode.Forbidden;
		}

		if (Timeout().IsMatch(message))
		{
			return HttpStatusCode.RequestTimeout;
		}

		return ServerFailure().IsMatch(message) ? HttpStatusCode.InternalServerError : HttpStatusCode.BadRequest;
	}

	[GeneratedRegex("""(?<=://)[^/\s"']*@""", Options)]
	private static partial Regex UrlUser();

	[GeneratedRegex(@"authorization failed|no basic auth credentials", Options)]
	private static partial Regex Refused();

	[GeneratedRegex(@"no such network|network not found|network \S+ not found", Options)]
	private static partial Regex MissingNetwork();

	[GeneratedRegex(@"no such image|image '[^']*' not found|manifest unknown|manifest for \S+ not found|failed to resolve reference .*: not found|repository does not exist", Options)]
	private static partial Regex MissingImage();

	[GeneratedRegex(@"no such container|container '[^']*' not found|WSLC_E_CONTAINER_NOT_FOUND", Options)]
	private static partial Regex MissingContainer();

	[GeneratedRegex(@"no such volume|volume '[^']*' not found", Options)]
	private static partial Regex MissingVolume();

	[GeneratedRegex(@"could not find the file \S+ in container", Options)]
	private static partial Regex MissingFile();

	[GeneratedRegex(@"no such object|object not found", Options)]
	private static partial Regex MissingObject();

	[GeneratedRegex(@"already in progress|already in use|already exists|is not running|is not paused|is already paused|is paused|port is already allocated|has active endpoints|volume is in use|\bconflict\b", Options)]
	private static partial Regex Conflict();

	[GeneratedRegex(@"toomanyrequests|too many requests|rate limit", Options)]
	private static partial Regex TooManyRequests();

	[GeneratedRegex(@"unauthorized|authentication required|authorization failed|incorrect username or password", Options)]
	private static partial Regex Unauthorized();

	[GeneratedRegex(@"cannot connect to the docker daemon|failed to connect to the docker API|error during connect|is the docker daemon running", Options)]
	private static partial Regex Unavailable();

	[GeneratedRegex(@"permission denied|access denied|denied:", Options)]
	private static partial Regex Forbidden();

	[GeneratedRegex(@"i/o timeout|TLS handshake timeout|context deadline exceeded|Client\.Timeout", Options)]
	private static partial Regex Timeout();

	[GeneratedRegex(@"connection reset by peer|unexpected EOF|internal server error|bad gateway|service unavailable|gateway time-?out", Options)]
	private static partial Regex ServerFailure();
}
