// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.TestKit.Live;

/// <summary>
/// Runs the body of a test and then a cleanup that must not hide what the body found: the failure of the body is always the one the test reports.
/// </summary>
/// <remarks>
/// A cleanup that runs in a <c>finally</c> block and throws replaces the exception that is already in flight, so an assertion that failed in the body would be reported as the failure
/// of the cleanup (a timeout, a dropped connection) or as a second assertion. Here the cleanup is bounded by a timeout of its own; its cancellation and its timeouts are never
/// findings; and its other failures (an assertion that its own run makes, such as the secret scan of the history) surface only when the body succeeded, because then nothing is
/// hidden. When the body failed, the failure of the cleanup is written to the output of the test and the failure of the body is rethrown unchanged.
/// </remarks>
internal static class BestEffortCleanup
{
	/// <summary>Runs <paramref name="body"/>, then <paramref name="cleanup"/> whether the body succeeded or not.</summary>
	/// <param name="body">The test.</param>
	/// <param name="cleanup">The cleanup; it is given a token that is cancelled when <paramref name="cleanupTimeout"/> has passed.</param>
	/// <param name="cleanupTimeout">The longest the cleanup may take.</param>
	/// <returns>A task that completes when both have finished.</returns>
	public static async Task RunAsync(Func<Task> body, Func<CancellationToken, Task> cleanup, TimeSpan cleanupTimeout)
	{
		ArgumentNullException.ThrowIfNull(body);
		ArgumentNullException.ThrowIfNull(cleanup);

		bool bodySucceeded = false;
		try
		{
			await body();
			bodySucceeded = true;
		}
		finally
		{
			using CancellationTokenSource limit = new(cleanupTimeout);
			try
			{
				await cleanup(limit.Token);
			}
			catch (Exception ex) when (ex is OperationCanceledException or TimeoutException)
			{
				Report(ex);
			}
			catch (Exception ex) when (!bodySucceeded && ex is not OutOfMemoryException)
			{
				Report(ex);
			}
		}
	}

	private static void Report(Exception exception) =>
		TestContext.Current.TestOutputHelper?.WriteLine($"The cleanup of the test did not finish and is ignored: {exception.GetType().Name}: {exception.Message}");
}
