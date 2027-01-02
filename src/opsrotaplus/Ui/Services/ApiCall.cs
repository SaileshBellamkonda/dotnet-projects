// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;

using Refit;

namespace GoldBull.OpsRotaPlus.Ui.Services;

/// <summary>Keeps a failed API call on the screen that made it, and words the failure.</summary>
internal static class ApiCall
{
	/// <summary>The largest page the lists of the API give.</summary>
	private const int PAGE_SIZE = 500;

	/// <summary>Runs one client call.</summary>
	/// <returns>The response, or <see langword="null"/> when the call threw instead of answering.</returns>
	/// <remarks>The client answers without a status when the API cannot be reached; a host's own client may throw.</remarks>
	public static async Task<TResponse?> TrySendAsync<TResponse>(Func<Task<TResponse>> call, CancellationToken cancellationToken)
		where TResponse : class, IApiResponse
	{
		try
		{
			return await call().ConfigureAwait(false);
		}
		catch (Exception exception) when (exception is HttpRequestException or ApiExceptionBase or TimeoutException
			|| (exception is OperationCanceledException && !cancellationToken.IsCancellationRequested))
		{
			return null;
		}
	}

	/// <summary>Reads every page of a list.</summary>
	/// <returns>The items, or <see langword="null"/> items with the status of the page that failed.</returns>
	public static async Task<(IReadOnlyList<T>? Items, HttpStatusCode? Status)> ReadAllAsync<T>(
		Func<int, int, Task<ApiResponse<ListResponse<T>>>> read,
		CancellationToken cancellationToken)
	{
		List<T> items = [];

		while (true)
		{
			ApiResponse<ListResponse<T>>? response = await TrySendAsync(() => read(items.Count, PAGE_SIZE), cancellationToken).ConfigureAwait(false);

			if (response is not { IsSuccessStatusCode: true, Content: { } page })
			{
				return (null, response?.StatusCode);
			}

			items.AddRange(page.Items);

			if (page.Items.Count < PAGE_SIZE)
			{
				return (items, response.StatusCode);
			}
		}
	}

	/// <summary>Gets the state of a screen that could not read what it shows.</summary>
	public static ViewStateKind StateOf(HttpStatusCode? status) => status switch
	{
		HttpStatusCode.Unauthorized => ViewStateKind.SignInRequired,
		HttpStatusCode.Forbidden => ViewStateKind.Forbidden,
		HttpStatusCode.NotFound => ViewStateKind.NotFound,
		_ => ViewStateKind.Error,
	};

	/// <summary>Words a failed call. It never repeats what the failure says, which may name internal addresses.</summary>
	public static string Describe(HttpStatusCode? status) => status switch
	{
		null => "The OpsRotaPlus API could not be reached.",
		HttpStatusCode.Unauthorized => "Your session has ended. Sign in again.",
		HttpStatusCode.Forbidden => "You do not have permission for this.",
		HttpStatusCode.NotFound => "There is nothing at this address.",
		>= HttpStatusCode.InternalServerError => $"The OpsRotaPlus API could not be reached, or failed (status {(int)status}).",
		_ => $"The OpsRotaPlus API refused the request (status {(int)status}).",
	};
}
