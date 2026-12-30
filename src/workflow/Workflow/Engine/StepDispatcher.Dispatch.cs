// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Logging.Abstractions;

namespace GoldBull.Workflow.Engine;

public sealed partial class StepDispatcher
{
	/// <summary>
	/// Dispatches one work item and returns the response event the workflow will observe.
	/// </summary>
	/// <param name="workItem">The claimed step work item.</param>
	/// <param name="cancellationToken">
	/// Observed by <see cref="StepRunContext.CancellationToken"/>, cancelled on a lost lease or a pump abort when
	/// dispatched through the pump; defaults to <see cref="CancellationToken.None"/> for a direct call, e.g. a test.
	/// </param>
	/// <returns>A task completing with the response event, a <see cref="StepCompletedRecord"/> or a <see cref="StepFailedRecord"/>.</returns>
	/// <remarks>
	/// Internal rather than private so the exception taxonomy can be proven directly, without standing up a pump
	/// and racing its fetch loop.
	/// </remarks>
	internal async Task<WorkflowEvent> DispatchAsync(StepWorkItem workItem, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(workItem);

		StepScheduledRecord scheduled = workItem.Message.Event as StepScheduledRecord
			?? throw new InvalidOperationException(
				$"Step work item '{workItem.Id}' carries a '{workItem.Message.Event.GetType().Name}' rather than a {nameof(StepScheduledRecord)}.");

		using IServiceScope? scope = ServiceScopeFactory?.CreateScope();

		// Declared after the scope, so it closes first: what disposing the step's services logs is not the step's.
		using WorkflowLogScope? capture = OpenCapture(workItem.Message.Instance, scheduled);
		DispatchContext context = new();
		context.SetProperty(workItem);
		context.SetProperty(scheduled);
		if (scope?.ServiceProvider is { } scopedProvider)
		{
			// The explicit type argument matters: DispatchContext keys properties by typeof(T).FullName, so letting
			// it infer the concrete DI container type would store this under the wrong key; middleware reads it
			// back as IServiceProvider (see IWorkflowWorkerBuilder's remarks on DispatchContext).
			context.SetProperty<IServiceProvider>(scopedProvider);
		}

		// Threaded into the terminal stage rather than inferred from the returned event, because the return alone
		// cannot tell an unregistered step from a step that threw (both are a StepFailedRecord) nor a middleware
		// short-circuit from a genuine empty completion. Seeded pessimistically: every path that leaves without a
		// response (an aborted work item, an exception escaping the pipeline) is an abort, and the finally below
		// is the only code guaranteed to run on those paths.
		// A scheduled name is whatever the workflow asked for, so a step that a prefix answers is measured and traced under the prefix. Found before the span
		// starts, so that not even a sampler sees the name.
		string measuredName = _catalog.FindPrefix(scheduled.Name, scheduled.Version) ?? scheduled.Name;
		StepDispatchOutcome outcome = new(measuredName);
		long startedAt = TimeProvider.GetTimestamp();

		// Server: this is the worker side of a scheduling request made in another process, and the workflow that
		// scheduled it does not block on it. Parented from what the scheduling turn persisted, never from the
		// ambient activity; see EngineTracing.StartRooted for why that distinction is not academic here.
		using Activity? activity = EngineTracing.StartRooted(
			ActivitySource,
			EngineTracing.SpanName(EngineTracing.STEP_SPAN, measuredName),
			ActivityKind.Server,
			EngineTracing.ParseContext(scheduled.TraceParent, scheduled.TraceState));

		activity?.SetTag(EngineMetrics.STEP_NAME_TAG, measuredName);
		activity?.SetTag(EngineTracing.INSTANCE_ID_ATTRIBUTE, workItem.Message.Instance.InstanceId);
		activity?.SetTag(EngineTracing.EXECUTION_ID_ATTRIBUTE, workItem.Message.Instance.ExecutionId);
		activity?.SetTag(EngineTracing.TASK_ID_ATTRIBUTE, scheduled.EventId);

		try
		{
			try
			{
				await _pipeline.RunAsync(context, ctx => RunStepAsync(ctx, workItem, scheduled, scope?.ServiceProvider, outcome, activity, cancellationToken)).ConfigureAwait(false);
			}
			catch (StepFailureException exception)
			{
				// Branch 2: the only step failure that travels through the middleware chain. Its own FailureDetails
				// are reported verbatim; deriving them again would flatten what the step deliberately described.
				outcome.Result = EngineMetrics.STEP_DECLARED_FAILURE;
				EngineLog.StepDeclaredFailure(Logger, _name, scheduled.Name, exception);
				activity?.AddException(exception);
				FailureDetails declaredFailure = exception.FailureDetails ?? FailureDetails.FromException(exception);
				activity?.SetTag(EngineTracing.FAILURE_CATEGORY_ATTRIBUTE, declaredFailure.Category.ToString());
				return new StepFailedRecord
				{
					EventId = -1,
					TaskScheduledId = scheduled.EventId,
					Reason = exception.Message,
					FailureDetails = declaredFailure,
				};
			}
			catch (Exception exception) when (!exception.IsFatal())
			{
				// Everything RunStepAsync's own catches deliberately leave uncaught (WorkAbortedException, a
				// non-failure abort, not a failure, and anything a user middleware component itself throws): the
				// finally below already flips this span to Error status for any of these, but without this the span
				// would carry no record of WHICH exception caused it. Rethrown unchanged; this only adds a diagnostic
				// event, it must never change what the caller observes.
				activity?.AddException(exception);
				throw;
			}

			// A middleware component may short-circuit without calling through, leaving no response at all. The
			// reference defaults that to a successful, empty completion rather than treating it as an error, but
			// it is counted separately, since a middleware silently swallowing every step in a deployment must not
			// look like a deployment where every step succeeds.
			WorkflowEvent? response = context.GetProperty<WorkflowEvent>();
			if (response is null)
			{
				// A middleware that swallowed the abort of an unresolved published step must not turn it into a completion.
				if (outcome.Unresolved is { } unresolved)
				{
					throw unresolved;
				}

				outcome.Result = EngineMetrics.STEP_SHORT_CIRCUITED;
				return new StepCompletedRecord { EventId = -1, TaskScheduledId = scheduled.EventId, Result = null };
			}

			return response;
		}
		finally
		{
			// The span was named before resolution could be attempted, so an unregistered step would otherwise
			// carry a free-form caller string as its name. Rewriting the display name is the only correction
			// available once a span has started, and it keeps the same bound the metric name tag has.
			if (activity is not null && string.Equals(outcome.Name, EngineMetrics.UNRESOLVED_NAME, StringComparison.Ordinal))
			{
				activity.DisplayName = EngineTracing.SpanName(EngineTracing.STEP_SPAN, EngineMetrics.UNRESOLVED_NAME);
			}

			activity?.SetTag(EngineMetrics.OUTCOME_TAG, outcome.Result);
			if (outcome.Result is not EngineMetrics.STEP_COMPLETED and not EngineMetrics.STEP_SHORT_CIRCUITED)
			{
				activity?.SetStatus(ActivityStatusCode.Error, outcome.Result);
			}

			Metrics.RecordStep(outcome.Name, outcome.Result, TimeProvider.GetElapsedTime(startedAt));
		}
	}

	/// <summary>Keeps what is logged while a step runs, its middleware and the engine's own report of a failure included.</summary>
	/// <returns>The open capture, or <see langword="null"/> when nothing is kept.</returns>
	private WorkflowLogScope? OpenCapture(WorkflowInstanceId instance, StepScheduledRecord scheduled)
	{
		if (LogWriter is not { } writer || instance.ExecutionId is not { } executionId)
		{
			return null;
		}

		string instanceId = instance.InstanceId;
		return WorkflowLogScope.Open(
			entry => writer.Write(instanceId, executionId, entry),
			writer.MaxEntryBytes,
			TimeProvider,
			scheduled.EventId,
			scheduled.Name);
	}

	/// <summary>The pipeline's terminal stage: resolve the step, run it, and stash the response.</summary>
	/// <remarks>
	/// Takes <paramref name="activity"/> as an explicit parameter rather than reading <see cref="Activity.Current"/>:
	/// this codebase deliberately threads span references through rather than relying on ambient flow surviving
	/// wherever a future change might introduce a detached continuation.
	/// </remarks>
	private async Task RunStepAsync(DispatchContext context, StepWorkItem workItem, StepScheduledRecord scheduled, IServiceProvider? serviceProvider, StepDispatchOutcome outcome, Activity? activity, CancellationToken cancellationToken)
	{
		StepDefinition step;
		try
		{
			// A published step another worker of the hub may resolve is abandoned rather than failed: nothing is recorded, so a replay sees no difference.
			if (WorkflowPublishedSteps.IsPublished(scheduled.Name) && !_catalog.TryResolve(scheduled.Name, scheduled.Version, out _, out _))
			{
				outcome.Name = EngineMetrics.UNRESOLVED_NAME;
				outcome.Result = EngineMetrics.STEP_UNRESOLVED;
				outcome.Unresolved = new WorkAbortedException(NotRegistered(scheduled));
				throw outcome.Unresolved;
			}

			// Resolution lives here, inside the pipeline, so any other unregistered name is a failure the workflow can
			// observe and handle rather than a work item that abandons and retries forever.
			step = _catalog.CreateInstance(scheduled.Name, scheduled.Version, serviceProvider);
		}
		catch (Exception exception) when (exception is not StepFailureException and not WorkAbortedException && !exception.IsFatal())
		{
			// The name is dropped from the metric here, and only here: an unresolvable name is whatever string the
			// workflow asked for, and this is the one branch whose work item is retried forever, so tagging it
			// verbatim would mint a permanent new time series that never stops receiving points.
			outcome.Name = EngineMetrics.UNRESOLVED_NAME;
			outcome.Result = EngineMetrics.STEP_UNRESOLVED;
			EngineLog.StepUnresolved(Logger, _name, scheduled.Name, workItem.Id, exception);
			activity?.AddException(exception);
			FailureDetails unresolvedFailure = FailureDetails.FromException(exception);
			activity?.SetTag(EngineTracing.FAILURE_CATEGORY_ATTRIBUTE, unresolvedFailure.Category.ToString());
			context.SetProperty<WorkflowEvent>(new StepFailedRecord
			{
				EventId = -1,
				TaskScheduledId = scheduled.EventId,
				Reason = NotRegistered(scheduled),
				FailureDetails = unresolvedFailure,
			});
			return;
		}

		// A timeout is layered ON the abort token, never in place of it: whichever fires first still wins its own
		// branch below, since the abort token itself is untouched by the timeout source's own cancellation.
		using CancellationTokenSource? timeoutSource = scheduled.AttemptTimeout is { } attemptTimeout
			? new CancellationTokenSource(attemptTimeout, TimeProvider)
			: null;
		using CancellationTokenSource? combined = timeoutSource is not null
			? CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeoutSource.Token)
			: null;

		StepRunContext runContext = new()
		{
			Instance = workItem.Message.Instance,
			StepName = scheduled.Name,
			StepVersion = scheduled.Version,
			DeliveryCount = workItem.DequeueCount,
			MaxDeliveryAttempts = MaxDeliveryAttempts,
			CancellationToken = combined?.Token ?? cancellationToken,
			PayloadSerializer = PayloadSerializer,
		};

		try
		{
			string? result = await step.Run(runContext, scheduled.Input).ConfigureAwait(false);
			outcome.Result = EngineMetrics.STEP_COMPLETED;
			context.SetProperty<WorkflowEvent>(new StepCompletedRecord
			{
				EventId = -1,
				TaskScheduledId = scheduled.EventId,
				Result = result,
			});
		}
		catch (OperationCanceledException exception) when (timeoutSource is not null && timeoutSource.IsCancellationRequested)
		{
			// The attempt timeout fired. Unlike an abort, this is a genuine, retriable step failure the workflow
			// can observe (StepFailedRecord), not a silent abandon-and-retry with no record at all.
			outcome.Result = EngineMetrics.STEP_TIMED_OUT;
			EngineLog.StepTimedOut(Logger, _name, scheduled.Name, workItem.Id, scheduled.AttemptTimeout!.Value);
			StepTimeoutException timeoutException = new($"Step '{scheduled.Name}' exceeded its {scheduled.AttemptTimeout} attempt timeout.", exception);
			activity?.AddException(timeoutException);
			FailureDetails timeoutFailure = FailureDetails.FromException(timeoutException);
			activity?.SetTag(EngineTracing.FAILURE_CATEGORY_ATTRIBUTE, timeoutFailure.Category.ToString());
			context.SetProperty<WorkflowEvent>(new StepFailedRecord
			{
				EventId = -1,
				TaskScheduledId = scheduled.EventId,
				Reason = timeoutException.Message,
				FailureDetails = timeoutFailure,
			});
		}
		catch (OperationCanceledException exception) when (cancellationToken.IsCancellationRequested)
		{
			// Told to stop (a lost lease or a pump abort), not a step failure: rethrown as WorkAbortedException so
			// DispatchAsync's own catch lets it propagate rather than recording a fabricated StepFailedRecord the
			// workflow would otherwise observe as a genuine failure for work that was never actually finished.
			throw new WorkAbortedException($"Step '{scheduled.Name}' was aborted before it finished.", exception);
		}
		catch (Exception exception) when (exception is not StepFailureException and not WorkAbortedException && !exception.IsFatal())
		{
			// Branch 1: caught INSIDE the terminal stage, so middleware sees a normal return with the failure
			// already recorded. Moving this catch outside the pipeline would silently change what every
			// middleware component observes.
			outcome.Result = EngineMetrics.STEP_FAILED;
			EngineLog.StepUnhandledException(Logger, _name, scheduled.Name, exception);
			activity?.AddException(exception);
			FailureDetails unhandledFailure = FailureDetails.FromException(exception);
			activity?.SetTag(EngineTracing.FAILURE_CATEGORY_ATTRIBUTE, unhandledFailure.Category.ToString());
			context.SetProperty<WorkflowEvent>(new StepFailedRecord
			{
				EventId = -1,
				TaskScheduledId = scheduled.EventId,
				Reason = exception.Message,
				FailureDetails = unhandledFailure,
			});
		}
	}

	/// <summary>Says that nothing on this dispatcher resolves a scheduled step.</summary>
	private string NotRegistered(StepScheduledRecord scheduled)
		=> $"Step '{scheduled.Name}' (version '{scheduled.Version ?? string.Empty}') is not registered with dispatcher '{_name}'.";

	/// <summary>Carries what a dispatch turned out to be, from wherever that becomes known back to the one place it is recorded.</summary>
	/// <remarks>A mutable holder rather than a return value: the terminal stage's signature is fixed by the pipeline, which awaits a plain <see cref="Task"/>.</remarks>
	private sealed class StepDispatchOutcome(string name)
	{
		/// <summary>Gets or sets the step name to tag with, the scheduled name or the prefix that answers it, replaced by a sentinel if it turns out not to be registered.</summary>
		public string Name { get; set; } = name;

		/// <summary>Gets or sets how the dispatch ended, defaulting to "no response was produced".</summary>
		public string Result { get; set; } = EngineMetrics.STEP_ABORTED;

		/// <summary>Gets or sets the abort of a published step that nothing here resolves.</summary>
		public WorkAbortedException? Unresolved { get; set; }
	}

	/// <summary>Builds a non-retriable <see cref="StepFailedRecord"/> for a step that exceeded its delivery limit, without ever running it.</summary>
	private StepFailedRecord BuildPoisonResponse(StepWorkItem workItem, int maxDeliveries)
	{
		StepScheduledRecord? scheduled = workItem.Message.Event as StepScheduledRecord;
		string stepName = scheduled?.Name ?? EngineMetrics.UNRESOLVED_NAME;

		string message = $"Step '{stepName}' exceeded its maximum of {maxDeliveries} delivery attempts and was failed outright rather than run again";

		// A published step is abandoned while it cannot run, so the failure that ends it says why.
		if (scheduled is not null && WorkflowPublishedSteps.IsPublished(stepName))
		{
			message += _catalog.TryResolve(stepName, scheduled.Version, out _, out _)
				? ": it was left for redelivery each time."
				: ": " + NotRegistered(scheduled);
		}
		else
		{
			message += ".";
		}

		PoisonedWorkItemException poisonException = new(message);

		FailureDetails failureDetails = new(
			errorType: poisonException.GetType().FullName!,
			errorMessage: poisonException.Message,
			isNonRetriable: true,
			properties: new Dictionary<string, string>(StringComparer.Ordinal)
			{
				["attempts"] = workItem.DequeueCount.ToString(CultureInfo.InvariantCulture),
			});

		Metrics.WorkItemPoisoned(_name);
		EngineLog.StepPoisoned(Logger, _name, stepName, workItem.Id, workItem.DequeueCount);

		return new StepFailedRecord
		{
			EventId = -1,
			TaskScheduledId = scheduled?.EventId ?? -1,
			Reason = poisonException.Message,
			FailureDetails = failureDetails,
		};
	}

	private async Task ProcessAsync(StepWorkItem workItem, CancellationToken abortToken)
	{
		StepScheduledRecord? step = workItem.Message.Event as StepScheduledRecord;
		using IDisposable? dispatchScope = Logger.DispatchScope(workItem.Message.Instance.InstanceId, workItem.Message.Instance.ExecutionId, step?.EventId, step?.Name);

		// Checked before DispatchAsync ever runs the pipeline: a step that has already been claimed this many
		// times is failed outright instead of being given one more attempt, mirroring WorkflowDispatcher's own
		// crash-loop gate. No lease renewal is started for this path: the response below completes immediately.
		bool published = WorkflowPublishedSteps.IsPublished(step?.Name);
		int maxDeliveries = published && MaxDeliveryAttempts > 0 ? Math.Max(MaxDeliveryAttempts, PUBLISHED_STEP_DELIVERY_ATTEMPTS) : MaxDeliveryAttempts;
		if (maxDeliveries > 0 && workItem.DequeueCount > maxDeliveries)
		{
			await _respond(workItem, BuildPoisonResponse(workItem, maxDeliveries)).ConfigureAwait(false);
			return;
		}

		using CancellationTokenSource renewCancellation = new();

		// Unlike WorkflowDispatcher, a lease lost here does not need to be distinguished from a pump abort by the
		// exception type that comes back out: both simply mean "this step was not performed," which is exactly
		// what WorkAbortedException (RunStepAsync's own catch, below) already models, so one combined token is
		// enough, with no separate lease-lost source to tell the two apart afterward.
		using CancellationTokenSource leaseLostSource = new();
		using CancellationTokenSource combined = CancellationTokenSource.CreateLinkedTokenSource(abortToken, leaseLostSource.Token);

		LockRenewalLoop renewalLoop = new(_name, TimeProvider, Logger)
		{
			MinInterval = MinRenewalInterval,
			MaxInterval = MaxRenewalInterval,
			SafetyMargin = RenewalSafetyMargin,
			Metrics = Metrics,
		};

		Task? renewTask = renewalLoop.StartIfNeeded(
			() => workItem.LockedUntilUtc,
			workItem.Id,
			RenewWorkItem is null ? null : ct => RenewWorkItem(workItem, ct),
			renewCancellation.Token,
			onLeaseLost: leaseLostSource.Cancel);

		try
		{
			WorkflowEvent response = await DispatchAsync(workItem, combined.Token).ConfigureAwait(false);
			await _respond(workItem, response).ConfigureAwait(false);
		}
		catch (WorkAbortedException exception)
		{
			// Branch 4: the work was not performed, so no response is recorded and the lease simply lapses.
			// Counted here rather than in the pump: swallowing the exception is what makes the pump take its
			// success path, so a pump-side counter alone would never see a single WorkAborted step abandon. The two
			// sites are mutually exclusive by construction: the pump only abandons what this catch let escape.
			Metrics.WorkItemAbandoned(_name);
			if (published && step is not null)
			{
				EngineLog.PublishedStepAbandoned(Logger, _name, step.Name, step.Version ?? string.Empty, workItem.Id, workItem.DequeueCount, exception.Message);
			}
			else
			{
				EngineLog.StepWorkAbandoned(Logger, _name, workItem.Id, exception.Message);
			}

			if (AbandonWorkItem is not null)
			{
				await AbandonWorkItem(workItem).ConfigureAwait(false);
			}
		}
		finally
		{
			if (renewTask is not null)
			{
				await renewCancellation.CancelAsync().ConfigureAwait(false);
				try
				{
					await renewTask.ConfigureAwait(false);
				}
				catch (Exception exception) when (!exception.IsFatal())
				{
					EngineLog.StepRenewalStopFailed(Logger, _name, workItem.Id, exception);
				}
			}
		}
	}
}
