// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Grpc.Core;

namespace GoldBull.LogMgmt.IngestService;

/// <summary>Accepts a call that shows a known key in the <c>x-api-key</c> header, for the application of that key.</summary>
internal sealed class ApiKeyAuthorizer(ApiKeys keys) : ILogCallAuthorizer
{
	public const string HEADER = "x-api-key";

	/// <inheritdoc/>
	public ValueTask<LogCallIdentity?> AuthorizeAsync(ServerCallContext context)
	{
		ArgumentNullException.ThrowIfNull(context);

		return ValueTask.FromResult(context.RequestHeaders.GetValue(HEADER) is { } key && keys.ApplicationOf(key) is { } application
			? new LogCallIdentity(application)
			: null);
	}
}
