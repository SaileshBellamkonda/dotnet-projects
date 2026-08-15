// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Api.Client;

/// <summary>
/// The workflow API did not answer within the limit that <see cref="WorkflowApiTimeoutHandler"/> enforces.
/// </summary>
/// <remarks>
/// Always the inner exception of an <see cref="HttpRequestException"/>, which is what a caller catches: it is the same kind
/// of failure as an API that cannot be reached. A caller that wants to tell the two apart, to say how long it waited, looks
/// for this type among the inner exceptions, because a <see cref="TimeoutException"/> alone is also what the framework
/// raises when a connection cannot be made.
/// </remarks>
public sealed class WorkflowApiTimeoutException : TimeoutException
{
	/// <summary>
	/// Initializes a new instance of the <see cref="WorkflowApiTimeoutException"/> class.
	/// </summary>
	public WorkflowApiTimeoutException()
		: this(string.Empty)
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="WorkflowApiTimeoutException"/> class with a message.
	/// </summary>
	/// <param name="message">What happened.</param>
	public WorkflowApiTimeoutException(string message)
		: base(message)
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="WorkflowApiTimeoutException"/> class with a message and what caused it.
	/// </summary>
	/// <param name="message">What happened.</param>
	/// <param name="innerException">The cancellation that ended the request.</param>
	public WorkflowApiTimeoutException(string message, Exception? innerException)
		: base(message, innerException)
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="WorkflowApiTimeoutException"/> class for a limit that ran out, with the
	/// message <c>The workflow API did not answer within 30 seconds.</c>.
	/// </summary>
	/// <param name="limit">How long the request was allowed to wait.</param>
	/// <param name="innerException">The cancellation that ended the request.</param>
	public WorkflowApiTimeoutException(TimeSpan limit, Exception? innerException)
		: base(string.Create(CultureInfo.InvariantCulture, $"The workflow API did not answer within {DescribeWait(limit)}."), innerException)
	{
		Limit = limit;
	}

	/// <summary>
	/// Gets how long the request was allowed to wait for the API to answer.
	/// </summary>
	/// <value>The limit that ran out; <see cref="TimeSpan.Zero"/> for an exception made without one.</value>
	public TimeSpan Limit { get; }

	/// <summary>
	/// Gets the limit as it is told to a person: whole seconds as <c>30 seconds</c>, one as <c>1 second</c>, a fraction as
	/// <c>90.5 seconds</c>, always in the invariant culture.
	/// </summary>
	/// <value>The limit in words, for the sentence "did not answer within ...".</value>
	public string WaitedFor => DescribeWait(Limit);

	/// <summary>Finds the timeout of the handler among the inner exceptions of a failure.</summary>
	/// <param name="failure">What a call threw, or the <c>Error</c> of a response of the generated client.</param>
	/// <returns>The first <see cref="WorkflowApiTimeoutException"/> in the chain of inner exceptions, <paramref name="failure"/> itself included, or <see langword="null"/> if the failure is not the handler's timeout.</returns>
	/// <remarks>
	/// The generated client wraps the transport's failure in an <c>ApiRequestException</c>, and a permission lookup wraps that
	/// once more, so the exception that was thrown is not the one to test.
	/// </remarks>
	public static WorkflowApiTimeoutException? FindIn(Exception? failure)
	{
		for (Exception? current = failure; current is not null; current = current.InnerException)
		{
			if (current is WorkflowApiTimeoutException timeout)
			{
				return timeout;
			}
		}

		return null;
	}

	/// <summary>Tells a wait in words.</summary>
	/// <param name="wait">How long.</param>
	/// <returns>The wait in seconds, with its unit.</returns>
	internal static string DescribeWait(TimeSpan wait)
		=> string.Create(
			CultureInfo.InvariantCulture,
			$"{wait.TotalSeconds} {(wait == TimeSpan.FromSeconds(1) ? "second" : "seconds")}");
}
