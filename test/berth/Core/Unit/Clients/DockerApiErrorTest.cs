// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Unit.Clients;

public sealed class DockerApiErrorTest
{
	[Theory]
	[InlineData(HttpStatusCode.RequestTimeout)]
	[InlineData(HttpStatusCode.TooManyRequests)]
	[InlineData(HttpStatusCode.InternalServerError)]
	[InlineData(HttpStatusCode.NotImplemented)]
	[InlineData(HttpStatusCode.BadGateway)]
	[InlineData(HttpStatusCode.ServiceUnavailable)]
	[InlineData(HttpStatusCode.GatewayTimeout)]
	[InlineData((HttpStatusCode)599)]
	public void IdentifiesTransientStatusCode(HttpStatusCode statusCode)
		=> Assert.True(DockerApiError.IsTransient(new DockerApiException(statusCode, null)));

	[Theory]
	[InlineData(typeof(HttpRequestException))]
	[InlineData(typeof(IOException))]
	[InlineData(typeof(SocketException))]
	[InlineData(typeof(TimeoutException))]
	[InlineData(typeof(TaskCanceledException))]
	public void IdentifiesTransientException(Type type)
		=> Assert.True(DockerApiError.IsTransient((Exception)Activator.CreateInstance(type)!));

	[Theory]
	[InlineData(HttpStatusCode.BadRequest)]
	[InlineData(HttpStatusCode.Unauthorized)]
	[InlineData(HttpStatusCode.Forbidden)]
	[InlineData(HttpStatusCode.NotFound)]
	[InlineData(HttpStatusCode.Conflict)]
	[InlineData(HttpStatusCode.UnprocessableEntity)]
	[InlineData((HttpStatusCode)600)]
	public void IdentifiesPermanentStatusCode(HttpStatusCode statusCode)
		=> Assert.False(DockerApiError.IsTransient(new DockerApiException(statusCode, null)));

	[Theory]
	[InlineData(typeof(InvalidOperationException))]
	public void IdentifiesPermanentException(Type type)
		=> Assert.False(DockerApiError.IsTransient((Exception)Activator.CreateInstance(type)!));

	[Fact]
	public void ReturnsStatusCodeReasonForDockerApiException()
	{
		// Given
		const string sensitiveResponse = "registry response containing a secret";

		// When
		string reason = DockerApiError.GetReason(new DockerApiException(HttpStatusCode.InternalServerError, sensitiveResponse));

		// Then
		Assert.Equal("Docker API status code 500 (InternalServerError)", reason);
		Assert.DoesNotContain(sensitiveResponse, reason, StringComparison.Ordinal);
	}

	[Fact]
	public void ReturnsTypeNameReasonForOtherException() => Assert.Equal(nameof(TimeoutException), DockerApiError.GetReason(new TimeoutException()));
}
