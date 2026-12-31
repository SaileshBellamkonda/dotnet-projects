// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.Metrics;

namespace GoldBull.Workflow.Steps.Ansible.Internal;

/// <summary>The failure envelope and the meters of the steps.</summary>
internal sealed partial class AnsibleSteps
{
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Any failure becomes a StepFailureException that holds no secret.")]
	private async Task<T> GuardAsync<T>(string step, string meter, Func<Task<T>> run, CancellationToken cancellationToken)
	{
		cancellationToken.ThrowIfCancellationRequested();
		UpDownCounter<long> active = _meter.CreateUpDownCounter<long>(meter + ".active");
		_meter.CreateCounter<long>(meter + ".runs").Add(1);
		active.Add(1);
		try
		{
			return await run().ConfigureAwait(false);
		}
		catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
		{
			throw;
		}
		catch (Exception exception) when (exception is not (OutOfMemoryException or StackOverflowException))
		{
			_meter.CreateCounter<long>(meter + ".failures").Add(1);

			// Another message could repeat what a server sent, so only the type goes on
			throw exception switch
			{
				StepFailureException refused => refused,
				// Its message names the connection and the reason only
				ConnectionException connection when connection.Reason is ConnectionFailureReason.UnknownConnection or ConnectionFailureReason.StepNotAllowed
					or ConnectionFailureReason.UnknownAuthentication or ConnectionFailureReason.RequestRefused or ConnectionFailureReason.AddressBlocked
					=> AnsibleGuard.Refused(connection.Message),
				ConnectionException connection => new StepFailureException(connection.Message, connection),
				_ => new StepFailureException($"{step} failed with {exception.GetType().Name}.", (FailureDetails?)null),
			};
		}
		finally
		{
			active.Add(-1);
		}
	}
}
