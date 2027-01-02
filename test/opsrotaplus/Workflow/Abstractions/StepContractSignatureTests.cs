// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Workflow;

/// <summary>
/// Pins what a workflow history records and a worker registers for each step contract: the step name and version, the
/// method signature and the catalogue statements.
/// </summary>
/// <remarks>
/// The expected values are the published contract of version 1. A send step takes ids, target names or connection names,
/// never an address, and takes its text as <see cref="MaskedText"/> or <see cref="MaskedJson"/>.
/// </remarks>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class StepContractSignatureTests
{
	private const string CANCELLATION = "CancellationToken cancellationToken?";
	private const string CONTEXT = "StepRunContext context?";

	private static readonly Dictionary<string, string> _expected = new(StringComparer.Ordinal)
	{
		["OpsRotaPlus/GetApplicableAutomationRule"] = Signature("IOpsRotaPlusCoreSteps", "Task<Guid?> GetApplicableAutomationRuleAsync",
			"MaskedJson ticketData", "Int32? lastProcessedRuleOrder?"),
		["OpsRotaPlus/GetNextAvailableResource"] = Signature("IOpsRotaPlusCoreSteps", "Task<Guid?> GetNextAvailableResourceAsync",
			"Guid assignmentGroupId", "DateTimeOffset startTime", "DateTimeOffset endTime", "IEnumerable<Guid> excludeResourceIds?"),
		["OpsRotaPlus/GetApplicableEscalationMatrixId"] = Signature("IOpsRotaPlusCoreSteps", "Task<Guid?> GetApplicableEscalationMatrixIdAsync",
			"Guid assignmentGroupId", "MaskedJson ticketData", "Int32? lastProcessedLevel?"),
		["OpsRotaPlus/SendEmail"] = Signature("IOpsRotaPlusEmailNotificationSteps", "Task<Boolean> SendEmailAsync",
			"Guid userId", "MaskedText subject", "MaskedText body"),
		["OpsRotaPlus/SendSms"] = Signature("IOpsRotaPlusSmsNotificationSteps", "Task<String> SendSmsAsync",
			"Guid userId", "MaskedText message"),
		["OpsRotaPlus/GetSmsStatus"] = Signature("IOpsRotaPlusSmsStatusSteps", "Task<SmsStatus> GetSmsStatusAsync",
			"String smsId"),
		["OpsRotaPlus/MakePhoneCall"] = Signature("IOpsRotaPlusPhoneCallNotificationSteps", "Task<String> MakePhoneCallAsync",
			"Guid userId", "MaskedText message"),
		["OpsRotaPlus/GetPhoneCallStatus"] = Signature("IOpsRotaPlusPhoneCallNotificationSteps", "Task<PhoneCallStatus> GetPhoneCallStatusAsync",
			"String callId"),
		["OpsRotaPlus/SendPushNotification"] = Signature("IOpsRotaPlusPushNotificationSteps", "Task<Boolean> SendPushNotificationAsync",
			"Guid userId", "MaskedText message"),
		["OpsRotaPlus/SendSlackMessageToUser"] = Signature("IOpsRotaPlusSlackNotificationSteps", "Task<Boolean> SendSlackMessageToUserAsync",
			"Guid userId", "MaskedText message"),
		["OpsRotaPlus/SendSlackMessageToGroup"] = Signature("IOpsRotaPlusSlackNotificationSteps", "Task<Boolean> SendSlackMessageToGroupAsync",
			"Guid groupId", "MaskedText message"),
		["OpsRotaPlus/SendSlackMessageToTarget"] = Signature("IOpsRotaPlusSlackNotificationSteps", "Task<Boolean> SendSlackMessageToTargetAsync",
			"String targetName", "MaskedText message"),
		["OpsRotaPlus/SendTeamsMessageToUser"] = Signature("IOpsRotaPlusTeamsNotificationSteps", "Task<Boolean> SendTeamsMessageToUserAsync",
			"Guid userId", "MaskedText message"),
		["OpsRotaPlus/SendTeamsMessageToGroup"] = Signature("IOpsRotaPlusTeamsNotificationSteps", "Task<Boolean> SendTeamsMessageToGroupAsync",
			"Guid groupId", "MaskedText message"),
		["OpsRotaPlus/SendTeamsMessageToTarget"] = Signature("IOpsRotaPlusTeamsNotificationSteps", "Task<Boolean> SendTeamsMessageToTargetAsync",
			"String targetName", "MaskedText message"),
		["OpsRotaPlus/SendWebhookToUser"] = Signature("IOpsRotaPlusWebhookNotificationSteps", "Task<Boolean> SendWebhookToUserAsync",
			"Guid userId", "MaskedText payload", CONTEXT),
		["OpsRotaPlus/SendWebhookToGroup"] = Signature("IOpsRotaPlusWebhookNotificationSteps", "Task<Boolean> SendWebhookToGroupAsync",
			"Guid groupId", "MaskedText payload", CONTEXT),
		["OpsRotaPlus/SendWebhookToConnection"] = Signature("IOpsRotaPlusWebhookNotificationSteps", "Task<Boolean> SendWebhookToConnectionAsync",
			"String connectionName", "MaskedText payload", CONTEXT),
		["OpsRotaPlus/OpenAlert"] = Signature("IOpsRotaPlusEscalationSteps", "Task<AlertStateV1> OpenAlertAsync",
			"OpenAlertRequestV1 request"),
		["OpsRotaPlus/AssignOnCall"] = Signature("IOpsRotaPlusEscalationSteps", "Task<Guid?> AssignOnCallAsync",
			"AssignOnCallRequestV1 request"),
		["OpsRotaPlus/PlanLevels"] = Signature("IOpsRotaPlusEscalationSteps", "Task<IReadOnlyList<EscalationLevelV1>> PlanLevelsAsync",
			"PlanLevelsRequestV1 request"),
		["OpsRotaPlus/ResolveRecipients"] = Signature("IOpsRotaPlusEscalationSteps", "Task<ResolveRecipientsResultV1> ResolveRecipientsAsync",
			"ResolveRecipientsRequestV1 request"),
		["OpsRotaPlus/NotifyRecipient"] = Signature("IOpsRotaPlusEscalationSteps", "Task<NotifyRecipientResultV1> NotifyRecipientAsync",
			"NotifyRecipientRequestV1 request", CONTEXT),
		["OpsRotaPlus/NotifyFallback"] = Signature("IOpsRotaPlusEscalationSteps", "Task<NotifyFallbackResultV1> NotifyFallbackAsync",
			"NotifyFallbackRequestV1 request", CONTEXT),
		["OpsRotaPlus/CheckDelivery"] = Signature("IOpsRotaPlusEscalationSteps", "Task<DeliveryOutcomeV1> CheckDeliveryAsync",
			"CheckDeliveryRequestV1 request"),
		["OpsRotaPlus/CloseEscalation"] = Signature("IOpsRotaPlusEscalationSteps", "Task<AlertStateV1> CloseEscalationAsync",
			"CloseEscalationRequestV1 request"),
		["OpsRotaPlus/MatchAutomationRules"] = Signature("IOpsRotaPlusEscalationSteps", "Task<IReadOnlyList<AutomationMatchV1>> MatchAutomationRulesAsync",
			"MatchAutomationRulesRequestV1 request"),
		["OpsRotaPlus/EvaluateDeadline"] = Signature("IOpsRotaPlusEscalationSteps", "Task<DeadlineDecisionV1> EvaluateDeadlineAsync",
			"EvaluateDeadlineRequestV1 request", CONTEXT),
		["OpsRotaPlus/RemindAcknowledger"] = Signature("IOpsRotaPlusEscalationSteps", "Task<RemindAcknowledgerResultV1> RemindAcknowledgerAsync",
			"RemindAcknowledgerRequestV1 request", CONTEXT),
		["OpsRotaPlus/ReopenForDeadline"] = Signature("IOpsRotaPlusEscalationSteps", "Task<Boolean> ReopenForDeadlineAsync",
			"ReopenForDeadlineRequestV1 request"),
		["OpsRotaPlus/RecordAlertEvent"] = Signature("IOpsRotaPlusEscalationSteps", "Task<Boolean> RecordAlertEventAsync",
			"RecordAlertEventRequestV1 request"),
		["OpsRotaPlus/ParseAlert"] = Signature("IOpsRotaPlusIntakeSteps", "Task<ParseAlertResultV1> ParseAlertAsync",
			"ParseAlertRequestV1 request"),
		["OpsRotaPlus/ApplyAlert"] = Signature("IOpsRotaPlusIntakeSteps", "Task<ApplyAlertResultV1> ApplyAlertAsync",
			"ApplyAlertRequestV1 request"),
		["OpsRotaPlus/ReportIntakeFailure"] = Signature("IOpsRotaPlusIntakeSteps", "Task ReportIntakeFailureAsync",
			"ReportIntakeFailureRequestV1 request"),
		["OpsRotaPlus/NotifyHandOver"] = Signature("IOpsRotaPlusHandOverSteps", "Task<Boolean> NotifyHandOverAsync",
			"NotifyHandOverRequestV1 request"),
	};

	private static IEnumerable<(Type Interface, MethodInfo Method)> StepMethods() => typeof(IOpsRotaPlusCoreSteps).Assembly
		.GetExportedTypes()
		.Where(type => type.IsInterface)
		.SelectMany(type => type.GetMethods(), (type, method) => (type, method));

	private static string Signature(string interfaceName, string returnAndName, params string[] parameters)
		=> $"{interfaceName}: {returnAndName}({string.Join(", ", parameters.Append(CANCELLATION))})";

	// A trailing "?" marks a parameter with a default. Nullable reference types are not part of the runtime type.
	private static string Describe(Type interfaceType, MethodInfo method)
		=> $"{interfaceType.Name}: {Name(method.ReturnType)} {method.Name}("
			+ string.Join(", ", method.GetParameters()
				.Select(parameter => $"{Name(parameter.ParameterType)} {parameter.Name}{(parameter.HasDefaultValue ? "?" : string.Empty)}"))
			+ ")";

	private static string Name(Type type)
	{
		if (Nullable.GetUnderlyingType(type) is { } underlying)
		{
			return Name(underlying) + "?";
		}

		return type.IsGenericType
			? $"{type.Name[..type.Name.IndexOf('`', StringComparison.Ordinal)]}<{string.Join(", ", type.GetGenericArguments().Select(Name))}>"
			: type.Name;
	}

	[Fact]
	public void EveryStepMethod_HasTheNameAndSignatureOfTheContract()
	{
		SortedDictionary<string, string> actual = new(StringComparer.Ordinal);

		foreach ((Type interfaceType, MethodInfo method) in StepMethods())
		{
			// A method without the attribute is listed under its own name, so the difference shows which one it is.
			string name = method.GetCustomAttribute<StepAttribute>()?.Name ?? $"no [Step] on {interfaceType.Name}.{method.Name}";
			actual.Add(name, Describe(interfaceType, method));
		}

		Assert.Equal(new SortedDictionary<string, string>(_expected, StringComparer.Ordinal), actual);
	}

	[Fact]
	public void EveryStep_IsVersion1_HasALabelAndADescription_AndStatesThatItsConnectionsAreMarked()
	{
		List<string> violations = [];

		foreach ((Type interfaceType, MethodInfo method) in StepMethods())
		{
			StepAttribute? step = method.GetCustomAttribute<StepAttribute>();

			if (step is not { Version: "V1", ConnectionsMarked: true }
				|| string.IsNullOrWhiteSpace(step.Label)
				|| string.IsNullOrWhiteSpace(step.Description))
			{
				violations.Add($"{interfaceType.Name}.{method.Name}");
			}
		}

		Assert.Empty(violations);
	}

	[Fact]
	public void TheConnectionParameter_IsMarkedWithTheWebhookConnectionType_AndNoOtherParameterIsMarked()
	{
		List<string> marked = [.. StepMethods()
			.SelectMany(step => step.Method.GetParameters(), (step, parameter) => (step.Method, Parameter: parameter))
			.Select(item => (item.Method, item.Parameter, Mark: item.Parameter.GetCustomAttribute<ConnectionNameAttribute>()))
			.Where(item => item.Mark is not null)
			.Select(item => $"{item.Method.Name}({item.Parameter.Name}) {item.Mark!.ConnectionType}")];

		Assert.Equal(["SendWebhookToConnectionAsync(connectionName) opsrotaplus-webhook"], marked);
	}
}
