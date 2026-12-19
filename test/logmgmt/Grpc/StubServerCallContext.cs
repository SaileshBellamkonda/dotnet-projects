// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.LogMgmt;

/// <summary>
/// A minimal <see cref="ServerCallContext"/> for unit-testing a gRPC service method without a server: it exposes only
/// the cancellation token the service observes and answers every other member with an inert default.
/// </summary>
internal sealed class StubServerCallContext(CancellationToken cancellationToken = default) : ServerCallContext
{
	private readonly Metadata _requestHeaders = [];
	private readonly Metadata _responseTrailers = [];
	private readonly Dictionary<object, object> _userState = [];

	/// <inheritdoc/>
	protected override string MethodCore => "/goldbull.core.logging.Log/Test";

	/// <inheritdoc/>
	protected override string HostCore => "localhost";

	/// <inheritdoc/>
	protected override string PeerCore => "test-peer";

	/// <inheritdoc/>
	protected override DateTime DeadlineCore => DateTime.MaxValue;

	/// <inheritdoc/>
	protected override Metadata RequestHeadersCore => _requestHeaders;

	/// <inheritdoc/>
	protected override CancellationToken CancellationTokenCore => cancellationToken;

	/// <inheritdoc/>
	protected override Metadata ResponseTrailersCore => _responseTrailers;

	/// <inheritdoc/>
	protected override IDictionary<object, object> UserStateCore => _userState;

	/// <inheritdoc/>
	protected override Status StatusCore { get; set; }

	/// <inheritdoc/>
	protected override WriteOptions? WriteOptionsCore { get; set; }

	/// <inheritdoc/>
	protected override AuthContext AuthContextCore => new(null, new Dictionary<string, List<AuthProperty>>());

	/// <inheritdoc/>
	protected override ContextPropagationToken CreatePropagationTokenCore(ContextPropagationOptions? options) => throw new NotSupportedException();

	/// <inheritdoc/>
	protected override Task WriteResponseHeadersAsyncCore(Metadata responseHeaders) => Task.CompletedTask;
}
