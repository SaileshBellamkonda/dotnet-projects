// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.Metrics;
using System.Text.RegularExpressions;

namespace GoldBull.Workflow.Steps.Entra.Internal;

/// <summary>Manages users of Microsoft Entra ID through Microsoft Graph.</summary>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Instantiated by the dependency injection registration.")]
internal sealed partial class EntraSteps(
	IConnectionSource connections,
	IConnectionHttpClientProvider clients,
	IConnectionRedactor redactor,
	EntraStepOptions options,
	ILogger<EntraSteps>? logger = null,
	IMeterFactory? meterFactory = null) : IEntraSteps
{
	/// <summary>The prefix of the step names, which own the connection type.</summary>
	public const string STEP_PREFIX = "Entra/";

	/// <summary>The connection type.</summary>
	public const string CONNECTION_TYPE = "entra";

	private static readonly string[] _writeOperations =
		["CreateUser", "UpdateUser", "SetAccountEnabled", "AddGroupMember", "RemoveGroupMember", "RevokeSignInSessions"];

	private readonly Meter _meter = meterFactory?.Create(WorkflowInfrastructureMeter.Instance.Name, "V1") ?? WorkflowInfrastructureMeter.Instance;

	/// <summary>Says whether a text is a domain name.</summary>
	public static bool IsDomain(string name) => Domain().IsMatch(name);

	/// <summary>Says whether a name is that of a write step.</summary>
	public static bool IsWriteOperation(string name) => _writeOperations.Contains(name, StringComparer.OrdinalIgnoreCase);

	/// <inheritdoc/>
	public Task<EntraUserResultV1> GetUserV1Async(EntraUserRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		return GuardAsync("Entra/GetUser", () => GetUserAsync(request, context, cancellationToken), cancellationToken);
	}

	/// <inheritdoc/>
	public Task<EntraFindUsersResultV1> FindUsersV1Async(EntraFindUsersRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		return GuardAsync("Entra/FindUsers", () => FindUsersAsync(request, context, cancellationToken), cancellationToken);
	}

	/// <inheritdoc/>
	public Task<EntraWriteResultV1> CreateUserV1Async(EntraCreateUserRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		return GuardAsync("Entra/CreateUser", () => CreateUserAsync(request, context, cancellationToken), cancellationToken);
	}

	/// <inheritdoc/>
	public Task<EntraWriteResultV1> UpdateUserV1Async(EntraUpdateUserRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		return GuardAsync("Entra/UpdateUser", () => UpdateUserAsync(request, context, cancellationToken), cancellationToken);
	}

	/// <inheritdoc/>
	public Task<EntraWriteResultV1> SetAccountEnabledV1Async(EntraSetAccountEnabledRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		return GuardAsync("Entra/SetAccountEnabled", () => SetAccountEnabledAsync(request, context, cancellationToken), cancellationToken);
	}

	/// <inheritdoc/>
	public Task<EntraWriteResultV1> AddGroupMemberV1Async(EntraGroupMemberRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		return GuardAsync("Entra/AddGroupMember", () => ChangeMemberAsync("AddGroupMember", request, add: true, context, cancellationToken), cancellationToken);
	}

	/// <inheritdoc/>
	public Task<EntraWriteResultV1> RemoveGroupMemberV1Async(EntraGroupMemberRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		return GuardAsync("Entra/RemoveGroupMember", () => ChangeMemberAsync("RemoveGroupMember", request, add: false, context, cancellationToken), cancellationToken);
	}

	/// <inheritdoc/>
	public Task<EntraWriteResultV1> RevokeSignInSessionsV1Async(EntraUserRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		return GuardAsync("Entra/RevokeSignInSessions", () => RevokeAsync(request, context, cancellationToken), cancellationToken);
	}

	private static StepFailureException Refuse(string message) => new(message, (FailureDetails?)null);

	// A refusal that stays the same on every attempt
	private static StepFailureException Deny(string message) => new(message, new FailureDetails(typeof(StepFailureException).FullName!, message, isNonRetriable: true));

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Any failure becomes a StepFailureException that holds no secret.")]
	private async Task<T> GuardAsync<T>(string step, Func<Task<T>> run, CancellationToken cancellationToken)
	{
		cancellationToken.ThrowIfCancellationRequested();
		string meter = "step.entra_" + step[STEP_PREFIX.Length..].ToUpperInvariant();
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

			// Another message could repeat text of the service, so only the type goes on
			StepFailureException failure = exception switch
			{
				StepFailureException refused => refused,
				// Written by this library or by the connections, which quote nothing of the service
				ConnectionException
				{
					Reason: ConnectionFailureReason.UnknownConnection or ConnectionFailureReason.StepNotAllowed or ConnectionFailureReason.UnknownAuthentication
						or ConnectionFailureReason.RequestRefused or ConnectionFailureReason.AddressBlocked
				} => Deny(exception.Message),
				ConnectionException => Refuse(exception.Message),
				InvalidOperationException => Deny(exception.Message),
				_ => Refuse($"{step} failed with {exception.GetType().Name}."),
			};
			if (logger is not null)
			{
				LogFailedStep(logger, step, failure.Message);
			}

			throw failure;
		}
		finally
		{
			active.Add(-1);
		}
	}

	[LoggerMessage(EventId = 2801, Level = LogLevel.Warning, Message = "{Step} failed: {Error}")]
	private static partial void LogFailedStep(ILogger logger, string step, string error);

	[GeneratedRegex(@"^[A-Za-z0-9-]+(\.[A-Za-z0-9-]+)+\z", RegexOptions.CultureInvariant)]
	private static partial Regex Domain();
}
