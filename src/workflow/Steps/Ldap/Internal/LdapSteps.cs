// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.Metrics;

namespace GoldBull.Workflow.Steps.Ldap.Internal;

/// <summary>Searches and manages the directory of a connection.</summary>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Instantiated by the dependency injection registration.")]
internal sealed partial class LdapSteps(
	IConnectionSource connections,
	LdapSettingsReader settingsReader,
	IConnectionRedactor redactor,
	LdapSessions sessions,
	LdapStepOptions options,
	ILogger<LdapSteps>? logger = null,
	IMeterFactory? meterFactory = null) : ILdapSteps
{
	/// <summary>The prefix of the step names, which own the connection type.</summary>
	public const string STEP_PREFIX = "Ldap/";

	// The most text of a server that goes into a failure
	private const int MAX_SERVER_TEXT = 200;

	private static readonly string[] _writeOperations =
		["CreateEntry", "SetAttributes", "AddGroupMember", "RemoveGroupMember", "EnableUser", "DisableUser", "Move"];

	private readonly Meter _meter = meterFactory?.Create(WorkflowInfrastructureMeter.Instance.Name, "V1") ?? WorkflowInfrastructureMeter.Instance;

	/// <summary>Says whether a name is that of a write step.</summary>
	public static bool IsWriteOperation(string name) => _writeOperations.Contains(name, StringComparer.OrdinalIgnoreCase);

	/// <inheritdoc/>
	public Task<LdapSearchResultV1> SearchV1Async(LdapSearchRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		return GuardAsync("Ldap/Search", () => SearchAsync(request, context, cancellationToken), cancellationToken);
	}

	/// <inheritdoc/>
	public Task<LdapGetEntryResultV1> GetEntryV1Async(LdapGetEntryRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		return GuardAsync("Ldap/GetEntry", () => GetEntryAsync(request, context, cancellationToken), cancellationToken);
	}

	/// <inheritdoc/>
	public Task<LdapWriteResultV1> CreateEntryV1Async(LdapCreateEntryRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		return GuardAsync("Ldap/CreateEntry", () => CreateEntryAsync(request, context, cancellationToken), cancellationToken);
	}

	/// <inheritdoc/>
	public Task<LdapWriteResultV1> SetAttributesV1Async(LdapSetAttributesRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		return GuardAsync("Ldap/SetAttributes", () => SetAttributesAsync(request, context, cancellationToken), cancellationToken);
	}

	/// <inheritdoc/>
	public Task<LdapWriteResultV1> AddGroupMemberV1Async(LdapGroupMemberRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		return GuardAsync("Ldap/AddGroupMember", () => ChangeMemberAsync("AddGroupMember", request, add: true, context, cancellationToken), cancellationToken);
	}

	/// <inheritdoc/>
	public Task<LdapWriteResultV1> RemoveGroupMemberV1Async(LdapGroupMemberRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		return GuardAsync("Ldap/RemoveGroupMember", () => ChangeMemberAsync("RemoveGroupMember", request, add: false, context, cancellationToken), cancellationToken);
	}

	/// <inheritdoc/>
	public Task<LdapWriteResultV1> EnableUserV1Async(LdapAccountRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		return GuardAsync("Ldap/EnableUser", () => ChangeAccountAsync("EnableUser", request, enable: true, context, cancellationToken), cancellationToken);
	}

	/// <inheritdoc/>
	public Task<LdapWriteResultV1> DisableUserV1Async(LdapAccountRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		return GuardAsync("Ldap/DisableUser", () => ChangeAccountAsync("DisableUser", request, enable: false, context, cancellationToken), cancellationToken);
	}

	/// <inheritdoc/>
	public Task<LdapWriteResultV1> MoveV1Async(LdapMoveRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		return GuardAsync("Ldap/Move", () => MoveAsync(request, context, cancellationToken), cancellationToken);
	}

	private static StepFailureException Refuse(string message) => new(message, (FailureDetails?)null);

	// A refusal that stays the same on every attempt
	private static StepFailureException Deny(string message) => new(message, new FailureDetails(typeof(StepFailureException).FullName!, message, isNonRetriable: true));

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Any failure becomes a StepFailureException that holds no secret.")]
	private async Task<T> GuardAsync<T>(string step, Func<Task<T>> run, CancellationToken cancellationToken)
	{
		cancellationToken.ThrowIfCancellationRequested();
		string meter = "step.ldap_" + step[STEP_PREFIX.Length..].ToUpperInvariant();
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

			// Another message could repeat text of the server, so only the type goes on
			StepFailureException failure = exception switch
			{
				StepFailureException refused => refused,
				// Written by this library or by the connections, which name no value
				ConnectionException
				{
					Reason: ConnectionFailureReason.UnknownConnection or ConnectionFailureReason.StepNotAllowed or ConnectionFailureReason.UnknownAuthentication
						or ConnectionFailureReason.RequestRefused or ConnectionFailureReason.AddressBlocked
				} => Deny(exception.Message),
				ConnectionException => Refuse(exception.Message),
				InvalidOperationException or FormatException => Deny(exception.Message),
				// Its message can hold text of the server, so only the reason goes on
				LdapSessionException lost => Refuse($"{step}: the connection to the server failed ({lost.Reason}); a write may still have happened."),
				TimeoutException => Refuse($"{step}: the server did not answer within {options.Timeout}; a write may still have happened."),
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

	// Everything of the request is judged before this, so that a refused request reaches no server
	private async Task<Directory> ConnectAsync(string name, StepRunContext? context, CancellationToken cancellationToken)
	{
		ConnectionDefinition connection = await connections.GetForStepAsync(name, context?.StepName, cancellationToken).ConfigureAwait(false);
		LdapSettings settings = await settingsReader.ReadAsync(connection, options, cancellationToken).ConfigureAwait(false);
		IConnectionRedaction redaction = await redactor.CreateAsync(connection, sentRequest: null, cancellationToken).ConfigureAwait(false);
		string Clean(string text) => redaction.Redact(text).Replace(settings.Password, "[redacted]", StringComparison.Ordinal);
		try
		{
			return new Directory(await sessions.OpenAsync(settings, cancellationToken).ConfigureAwait(false), Clean);
		}
		catch (LdapSessionException exception)
		{
			throw Refuse($"The connection '{name}' failed: {exception.Reason}. {Shorten(Clean(exception.Message))}");
		}
		catch (ArgumentException)
		{
			throw Deny($"The connection '{name}' cannot be used.");
		}
	}

	// Redacted before it is cut, so that no half of a secret is left
	private static string Shorten(string text)
		=> text.Length <= MAX_SERVER_TEXT ? text : text[..(char.IsHighSurrogate(text[MAX_SERVER_TEXT - 1]) ? MAX_SERVER_TEXT - 1 : MAX_SERVER_TEXT)];

	private static StepFailureException Refused(Directory directory, string what, LdapReply reply)
		=> Refuse($"The server refused to {what}: result code {reply.Code}. {Shorten(directory.Redact(reply.Message))}");

	[LoggerMessage(EventId = 2701, Level = LogLevel.Warning, Message = "{Step} failed: {Error}")]
	private static partial void LogFailedStep(ILogger logger, string step, string error);

	/// <summary>A signed in session and the redaction of its connection.</summary>
	private sealed record Directory(ILdapSession Session, Func<string, string> Redact) : IDisposable
	{
		public void Dispose() => Session.Dispose();
	}
}
