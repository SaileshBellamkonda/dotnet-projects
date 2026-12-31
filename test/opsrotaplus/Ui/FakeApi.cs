// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;
using System.Net;
using System.Reflection;
using System.Text;

namespace GoldBull.OpsRotaPlus.Ui;

/// <summary>One call the fake received.</summary>
internal sealed record ApiCall(string Name, IReadOnlyList<object?> Arguments);

/// <summary>
/// A stand-in for the typed API client. It records every call and answers with what <see cref="Returns"/> set up, else
/// with an empty list or a success without content.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "DispatchProxy derives a type from it.")]
public class FakeApi : DispatchProxy
{
	private static readonly RefitSettings _settings = new();

	private readonly Dictionary<string, Func<object?[], Task<object>>> _answers = new(StringComparer.Ordinal);

	private readonly ConcurrentQueue<ApiCall> _calls = new();

	/// <summary>Gets the fake as the client.</summary>
	public IOpsRotaPlusApiClient Client => (IOpsRotaPlusApiClient)(object)this;

	internal IReadOnlyList<ApiCall> Calls => [.. _calls];

	internal static FakeApi Create() => (FakeApi)(object)Create<IOpsRotaPlusApiClient, FakeApi>();

	/// <summary>Gets a response with content.</summary>
	internal static ApiResponse<T> Answer<T>(T? content, HttpStatusCode status = HttpStatusCode.OK)
		=> new(Message(status), content, _settings);

	/// <summary>Gets a response without content, for the calls that answer none.</summary>
	internal static ApiResponse<object> Status(HttpStatusCode status) => new(Message(status), null, _settings);

	internal static ApiResponse<ListResponse<T>> Items<T>(params T[] items)
		=> Answer(new ListResponse<T> { Items = items, TotalCount = items.Length });

	private static HttpResponseMessage Message(HttpStatusCode status) => new(status) { RequestMessage = new HttpRequestMessage() };

	/// <summary>Gets a refusal with the problem body the API sends.</summary>
	internal static ApiResponse<T> Refused<T>(HttpStatusCode status, string problem)
	{
		HttpRequestMessage request = new(HttpMethod.Post, "https://rota.example.com/");
		HttpResponseMessage response = new(status) { RequestMessage = request, Content = new StringContent(problem, Encoding.UTF8, "application/problem+json") };
		ApiException error = ApiException.Create(request, request.Method, response, _settings).GetAwaiter().GetResult();
		return new ApiResponse<T>(response, default, _settings, error);
	}

	internal FakeApi Returns(string member, Func<object?[], object> answer)
	{
		_answers[member] = arguments => Task.FromResult(answer(arguments));
		return this;
	}

	internal FakeApi Returns(string member, object response) => Returns(member, _ => response);

	/// <summary>Makes a member answer only when the task of the test completes.</summary>
	internal FakeApi Waits(string member, Func<object?[], Task<object>> answer)
	{
		_answers[member] = answer;
		return this;
	}

	/// <inheritdoc/>
	protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
	{
		ArgumentNullException.ThrowIfNull(targetMethod);
		object?[] arguments = args ?? [];
		_calls.Enqueue(new ApiCall(targetMethod.Name, arguments));

		Type result = targetMethod.ReturnType.GetGenericArguments()[0];
		Task<object> answer = _answers.TryGetValue(targetMethod.Name, out Func<object?[], Task<object>>? configured)
			? configured(arguments)
			: Task.FromResult(Nothing(result));

		return typeof(FakeApi).GetMethod(nameof(As), BindingFlags.NonPublic | BindingFlags.Static)!.MakeGenericMethod(result).Invoke(null, [answer]);
	}

	private static async Task<T> As<T>(Task<object> answer) => (T)await answer.ConfigureAwait(false);

	private static object Nothing(Type responseType)
	{
		if (!responseType.IsGenericType || responseType.GetGenericTypeDefinition() != typeof(ApiResponse<>))
		{
			return Status(HttpStatusCode.NoContent);
		}

		Type content = responseType.GetGenericArguments()[0];

		if (content.IsGenericType && content.GetGenericTypeDefinition() == typeof(ListResponse<>))
		{
			object list = typeof(FakeApi).GetMethod(nameof(Empty), BindingFlags.NonPublic | BindingFlags.Static)!
				.MakeGenericMethod(content.GetGenericArguments()[0]).Invoke(null, null)!;
			return list;
		}

		return Activator.CreateInstance(responseType, Message(HttpStatusCode.NotFound), null, _settings, null)!;
	}

	private static ApiResponse<ListResponse<T>> Empty<T>() => Items<T>();
}
