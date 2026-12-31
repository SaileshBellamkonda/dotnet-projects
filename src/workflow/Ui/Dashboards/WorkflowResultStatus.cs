// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;

using GoldBull.DataSources;

namespace GoldBull.Workflow.Ui.Dashboards;

/// <summary>What one read of the workflow API came to.</summary>
/// <typeparam name="T">The body of an answer.</typeparam>
/// <param name="Status">Whether the body was read, and why not.</param>
/// <param name="Content">The body, only when <paramref name="Status"/> is <see cref="DataStatus.Ok"/>.</param>
/// <param name="RetryAfter">How long the API asked to be left alone.</param>
internal readonly record struct ApiRead<T>(DataStatus Status, T? Content, TimeSpan? RetryAfter)
	where T : class;

/// <summary>Turns an answer, or the lack of one, into a status. Nothing of a refused or failed answer is kept.</summary>
internal static class WorkflowResultStatus
{
	public static async Task<ApiRead<T>> ReadAsync<T>(Func<Task<ApiResponse<T>>> call, CancellationToken cancellationToken)
		where T : class
	{
		try
		{
			using ApiResponse<T> response = await call().ConfigureAwait(false);
			cancellationToken.ThrowIfCancellationRequested();

			if (response is { IsSuccessStatusCode: true, Content: { } content })
			{
				return new(DataStatus.Ok, content, null);
			}

			return new(Of(response.StatusCode), null, response.Headers?.RetryAfter?.Delta);
		}
		catch (Exception exception) when (IsUnanswered(exception, cancellationToken))
		{
			return new(DataStatus.Unavailable, null, null);
		}
	}

	// A missing status means that nothing answered; a successful one with no body that the answer could not be read.
	private static DataStatus Of(HttpStatusCode? status) => status switch
	{
		null or HttpStatusCode.NotImplemented or HttpStatusCode.BadGateway or HttpStatusCode.ServiceUnavailable or HttpStatusCode.GatewayTimeout => DataStatus.Unavailable,
		HttpStatusCode.Unauthorized => DataStatus.SignInRequired,
		HttpStatusCode.Forbidden => DataStatus.Forbidden,
		HttpStatusCode.NotFound => DataStatus.NotFound,
		HttpStatusCode.TooManyRequests => DataStatus.Throttled,
		_ => DataStatus.Failed,
	};

	// A cancellation the caller did not ask for is the time limit of the client.
	private static bool IsUnanswered(Exception exception, CancellationToken cancellationToken)
		=> exception is HttpRequestException or ApiExceptionBase or TimeoutException
			|| (exception is OperationCanceledException && !cancellationToken.IsCancellationRequested);
}
