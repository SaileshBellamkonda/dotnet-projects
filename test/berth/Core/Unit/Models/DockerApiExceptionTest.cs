#nullable enable

using System;
using System.Net;

using Xunit;

namespace GoldBull.Berth.Tests.Unit.Models;

/// <summary>
/// Covers the library's runtime failures.
/// </summary>
public sealed class DockerApiExceptionTest
{
	/// <summary>
	/// The exception keeps what it is given and repeats the response in its message, which the removal of a container relies on.
	/// </summary>
	[Fact]
	public void ExceptionExposesStatusAndResponse()
	{
		GoldBull.Berth.Models.DockerApiException exception = new(HttpStatusCode.Conflict, "removal of container abc is already in progress");

		Assert.Equal(HttpStatusCode.Conflict, exception.StatusCode);
		Assert.Equal("removal of container abc is already in progress", exception.ResponseBody);
		Assert.Contains("removal of container abc is already in progress", exception.Message, StringComparison.Ordinal);
		Assert.Contains(nameof(HttpStatusCode.Conflict), exception.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// The specific failures are caught by a handler of the general one.
	/// </summary>
	[Fact]
	public void NotFoundExceptionsDeriveFromTheApiException()
	{
		Assert.IsAssignableFrom<GoldBull.Berth.Models.DockerApiException>(new GoldBull.Berth.Models.DockerContainerNotFoundException(HttpStatusCode.NotFound, null));
		Assert.IsAssignableFrom<GoldBull.Berth.Models.DockerApiException>(new GoldBull.Berth.Models.DockerImageNotFoundException(HttpStatusCode.NotFound, null));
		Assert.IsAssignableFrom<GoldBull.Berth.Models.DockerApiException>(new GoldBull.Berth.Models.DockerNetworkNotFoundException(HttpStatusCode.NotFound, null));
	}
}
