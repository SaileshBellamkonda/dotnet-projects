// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Core.Contracts;

using Microsoft.Extensions.Logging;

namespace GoldBull.NetTiller.Core.Telemetry;

/// <summary>
/// The hygiene of the log messages of <c>NetTiller.Core</c>, read from the attributes of the compiled assembly: every message has an explicit, unique event id inside a block of this assembly, a fixed template whose
/// placeholders match the parameters, and no parameter that could carry a secret, device text, a command, or an exception.
/// </summary>
/// <remarks>
/// These tests judge every <c>[LoggerMessage]</c> method of the assembly, including the ones added later: a message that breaks a rule fails here, which is the merge gate for the logs of the library.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class NetTillerLogHygieneTests
{
	/// <summary>The bounded string parameters that may appear at Information or above (everything else must be an enumeration, a number, a boolean, or a GUID).</summary>
	private static readonly HashSet<string> _boundedStringParameters = new(StringComparer.Ordinal)
	{
		"deviceType", "outcome", "operation", "exceptionType", "protocol", "cause",
	};

	/// <summary>The string parameters of one method that are bounded although their name is not on the list of bounded string parameters, each with the reason: the name is too general to be allowed for every message.</summary>
	private static readonly Dictionary<string, string[]> _boundedStringExemptions = new(StringComparer.Ordinal)
	{
		// The component of a governance call that did not answer in time is one of two constants of the library (the gate or the guard) and never text of a caller.
		["CallTimedOut"] = ["component"],
	};

	/// <summary>The parameters of one method that are allowed although their name is on the list of names that are forbidden at Information or above, each with the reason.</summary>
	private static readonly Dictionary<string, string[]> _endpointExemptions = new(StringComparer.Ordinal)
	{
		// The Warning of an abandoned close names the endpoint: it is configuration, not device text, and an operator has no other way to find the device whose close hung.
		["SessionCloseAbandoned"] = ["host", "port"],
	};

	private static readonly Regex _placeholder = PlaceholderPattern();

	private static readonly Regex _pascalCase = PascalCasePattern();

	private static readonly Regex _forbiddenAtInformation = ForbiddenAtInformationPattern();

	private static readonly Regex _secretLike = SecretLikePattern();

	[GeneratedRegex(@"\{([^{}]*)\}", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
	private static partial Regex PlaceholderPattern();

	[GeneratedRegex(@"^[A-Z][A-Za-z0-9]*$", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
	private static partial Regex PascalCasePattern();

	[GeneratedRegex(@"secret|password|passphrase|credential|token|key|command|output|banner|prompt|config|text|line|response|message|reason|detail|host|address|user|payload|data", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
	private static partial Regex ForbiddenAtInformationPattern();

	[GeneratedRegex(@"secret|password|passphrase|credential|token|private|passwd", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
	private static partial Regex SecretLikePattern();

	/// <summary>The owners that the tests of the reservations use; they are plain names, as the owner constant of a package is.</summary>
	private const string OWNER_ONE = "Hygiene.Package.One";

	private const string OWNER_TWO = "Hygiene.Package.Two";

	private const string OWNER_THREE = "Hygiene.Package.Three";

	private const string OWNER_PLUGINS = "Hygiene.Package.Plugins";

	private const string CONTENDER_PREFIX = "Hygiene.Contender.";

	/// <summary>The first id of the region of the packages: no block of the registry reaches it.</summary>
	private const int PACKAGE_REGION_FIRST = 14000;

	/// <summary>The number of threads that reserve at the same moment.</summary>
	private const int CONTENDERS = 8;

	/// <summary>The number of rounds of each test of the threads: a round is a fresh set of threads that start together, and a race between the read of the reservations and the write of one shows in some rounds and not in every one.</summary>
	private const int ROUNDS = 200;

	/// <summary>The first id of the windows of the rounds in which the threads ask for overlapping blocks: every round takes two ids, and no other test reserves an id from here to the first id of the next window.</summary>
	private const int OVERLAPPING_ROUNDS_FIRST = 19100;

	/// <summary>The first id of the windows of the rounds in which the threads ask for the same block: every round takes one id, and the window follows the last window of the overlapping rounds.</summary>
	private const int SAME_BLOCK_ROUNDS_FIRST = 19500;

	/// <summary>The time that a thread waits for the others, and that the test waits for the threads; neither is reached unless a thread is stuck.</summary>
	private static readonly TimeSpan _contentionTimeout = TimeSpan.FromSeconds(60);

	/// <summary>The blocks of the registry as they are pinned: the first id, the last id and the owner. A change to a block of this assembly, or to the set of blocks, fails the test that reads the table, and is made here on purpose.</summary>
	private static readonly (int First, int Last, LogEventOwner Owner)[] _pinnedRanges =
	[
		(1000, 1099, LogEventOwner.Core),
		(1100, 1199, LogEventOwner.Plugin),
		(1200, 1299, LogEventOwner.Plugin),
		(1300, 1999, LogEventOwner.Plugin),
		(2000, 2999, LogEventOwner.Core),
		(3000, 3999, LogEventOwner.Core),
		(4000, 4999, LogEventOwner.Core),
		(5000, 5999, LogEventOwner.Core),
		(6000, 6999, LogEventOwner.Core),
		(7000, 7999, LogEventOwner.Plugin),
		(8000, 8999, LogEventOwner.Core),
		(9000, 9099, LogEventOwner.Core),
		(9100, 9199, LogEventOwner.Core),
		(9200, 9299, LogEventOwner.Core),
		(10000, 10999, LogEventOwner.Core),
		(11000, 11999, LogEventOwner.Core),
		(12000, 12999, LogEventOwner.Plugin),
		(13000, 13999, LogEventOwner.Plugin),
	];

	/// <summary>The event ids that exist, by the nested class of the registry and the name of the constant. A dashboard or an alert rule filters on them, so none changes; a new id is added to the table, never edited in it.</summary>
	private static readonly Dictionary<string, int> _pinnedEventIds = new(StringComparer.Ordinal)
	{
		["Connection.SESSION_CLOSE_ABANDONED"] = 1000,
		["Connection.PROBE_COMPLETED"] = 1001,
		["Pool.SESSION_EVICTED"] = 6000,
		["Pool.SESSION_DISCARDED"] = 6001,
		["Pool.SWEEP_FAILED"] = 6002,
		["Lease.LEASE_LOST"] = 6100,
		["Lease.LEASE_STORE_UNAVAILABLE"] = 6101,
		["Lease.LEASE_RENEWAL_FAILED"] = 6102,
		["Lease.LEASE_RELEASE_FAILED"] = 6103,
		["Features.CAPABILITY_PROVIDER_FAILED"] = 10000,
		["Features.FACILITY_DISPOSE_FAILED"] = 10001,
		["Features.FEATURES_IN_FORCE"] = 10002,
		["Session.SESSION_PREPARED"] = 2000,
		["Session.SESSION_POISONED"] = 2001,
		["Session.CLEANUP_SKIPPED"] = 2002,
		["Session.CLEANUP_FAILED"] = 2003,
		["Session.TRANSPORT_CLOSE_FAILED"] = 2004,
		["Session.IGNORED_FAILURE"] = 2005,
		["Session.OPERATION_IGNORED_CLOSE"] = 2006,
		["Configuration.CONFIG_ERROR_DETECTED"] = 3000,
		["Configuration.CANDIDATE_NOT_CLEAN"] = 3001,
		["Configuration.CANDIDATE_DISCARDED"] = 3002,
		["Configuration.CANDIDATE_DISCARD_FAILED"] = 3003,
		["Operation.STARTED"] = 9000,
		["Operation.COMPLETED"] = 9001,
		["Operation.FAILED"] = 9002,
		["Transcript.UNAVAILABLE"] = 9100,
		["Transcript.LIMIT_REACHED"] = 9101,
		["Transcript.FILE_CREATED"] = 9102,
		["Governance.AUDIT_SINK_FAILED"] = 11000,
		["Governance.CONNECTION_GUARD_OBSERVE_FAILED"] = 11010,
		["Governance.CALL_TIMED_OUT"] = 11020,
	};

	/// <summary>One <c>[LoggerMessage]</c> method with the values of its attribute.</summary>
	private sealed record LogMessage(string Type, string Method, int EventId, string? EventName, LogLevel Level, string? Message, ParameterInfo[] Parameters, MethodInfo Info)
	{
		public string Name => $"{Type}.{Method}";

		/// <summary>The parameters the template can reference: everything but the logger.</summary>
		public IEnumerable<ParameterInfo> TemplateParameters => Parameters.Where(static parameter => parameter.ParameterType != typeof(ILogger));
	}

	private static List<LogMessage> Messages() =>
	[
		.. typeof(NetTillerLog).Assembly.GetTypes()
			.SelectMany(static type => type.GetMethods(BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
			.Select(static method => (Method: method, Attribute: method.GetCustomAttribute<LoggerMessageAttribute>()))
			.Where(static pair => pair.Attribute is not null)
			.Select(static pair => new LogMessage(
				pair.Method.DeclaringType!.Name,
				pair.Method.Name,
				pair.Attribute!.EventId,
				pair.Attribute.EventName,
				pair.Attribute.Level,
				pair.Attribute.Message,
				pair.Method.GetParameters(),
				pair.Method))
			.OrderBy(static message => message.EventId),
	];

	private static string ParametersOf(LogMessage message) => string.Join(", ", message.Parameters.Select(static parameter => $"{parameter.ParameterType.Name} {parameter.Name}"));

	/// <summary>
	/// Verifies that the scan sees the messages of the assembly (a hygiene test that finds nothing proves nothing).
	/// </summary>
	[Fact]
	public void Scan_FindsTheMessagesOfTheAssembly()
	{
		// Arrange and Act
		List<LogMessage> messages = Messages();

		// Assert
		Assert.True(messages.Count >= 5, $"only {messages.Count} messages were found.");
		Assert.Contains(messages, static message => message.Method == "SessionCloseAbandoned");
		Assert.Contains(messages, static message => message.Method == "OperationFailed");
	}

	/// <summary>
	/// Verifies that every message sets its event id explicitly (the generator would hash the method name otherwise), that the ids are unique, and that each lies in a block that belongs to this assembly.
	/// </summary>
	[Fact]
	public void EventIds_AreExplicit_Unique_AndInsideABlockOfThisAssembly()
	{
		// Arrange
		List<NetTillerLogEventRange> own = [.. NetTillerLogEvents.Ranges.Where(static range => range.Owner == LogEventOwner.Core)];
		List<Type> logTypes = [.. Messages().Select(static message => message.Info.DeclaringType!).Distinct()];

		// Act
		IReadOnlyList<string> violations = LogEventRangeValidator.ValidateEventIds(logTypes, own);

		// Assert
		Assert.Empty(violations);
	}

	/// <summary>
	/// Verifies that every message has a unique event name in PascalCase, so a filter can use either the id or the name.
	/// </summary>
	[Fact]
	public void EventNames_AreSet_Unique_AndPascalCase()
	{
		// Arrange
		List<LogMessage> messages = Messages();

		// Act and Assert
		Assert.All(messages, message => Assert.False(string.IsNullOrWhiteSpace(message.EventName), $"{message.Name} has no event name."));
		Assert.All(messages, message => Assert.Matches(_pascalCase, message.EventName!));
		foreach (IGrouping<string?, LogMessage> duplicate in messages.GroupBy(static message => message.EventName, StringComparer.Ordinal).Where(static group => group.Count() > 1))
		{
			Assert.Fail($"Event name {duplicate.Key} is used by {string.Join(", ", duplicate.Select(static message => message.Name))}.");
		}
	}

	/// <summary>
	/// Verifies the registry of blocks itself: sorted, no overlap, the two rows after the connection block of this assembly are set aside for packages, and the engine blocks are reserved for this assembly.
	/// </summary>
	[Fact]
	public void Ranges_AreSorted_DoNotOverlap_AndSetAsideTheRowsOfThePackages()
	{
		// Arrange
		IReadOnlyList<NetTillerLogEventRange> ranges = NetTillerLogEvents.Ranges;

		// Act and Assert
		Assert.Empty(LogEventRangeValidator.Validate(ranges));

		NetTillerLogEventRange firstRow = Assert.Single(ranges, static range => range.First == 1100);
		NetTillerLogEventRange secondRow = Assert.Single(ranges, static range => range.First == 1200);
		Assert.Equal((1199, LogEventOwner.Plugin), (firstRow.Last, firstRow.Owner));
		Assert.Equal((1299, LogEventOwner.Plugin), (secondRow.Last, secondRow.Owner));
		Assert.Contains(ranges, static range => range.First == 2000 && range.Last == 2999 && range.Owner == LogEventOwner.Core);
		Assert.Contains(ranges, static range => range.First == 3000 && range.Last == 3999 && range.Owner == LogEventOwner.Core);
	}

	/// <summary>
	/// Verifies that the rows that are set aside for packages name no protocol and no package: the area and the holder of every such row are neutral text, so a package takes its block through its own reservation and this assembly keeps no knowledge of what a package carries.
	/// </summary>
	[Fact]
	public void RowsOfThePackages_NameNoProtocolAndNoPackage()
	{
		// Arrange
		string[] forbiddenWords = ["ssh", "telnet", "netconf", "restconf", "snmp", "gnmi", "scp", "sftp", "nettiller"];

		// Act
		List<NetTillerLogEventRange> rows = [.. NetTillerLogEvents.Ranges.Where(static range => range.Owner == LogEventOwner.Plugin)];

		// Assert
		foreach (NetTillerLogEventRange row in rows)
		{
			foreach (string word in forbiddenWords)
			{
				Assert.DoesNotContain(word, row.Area, StringComparison.OrdinalIgnoreCase);
				Assert.DoesNotContain(word, row.Holder, StringComparison.OrdinalIgnoreCase);
			}
		}
	}

	/// <summary>
	/// Verifies that the rows that named a transport, a management protocol or a family of protocols hold the one neutral phrase that says the block is free for a package, at the same ids as before.
	/// </summary>
	[Fact]
	public void RowsOfThePackages_ThatOnceNamedAProtocol_AreReservedForPackages_AtTheSameIds()
	{
		// Arrange
		(int First, int Last)[] extents = [(1100, 1199), (1200, 1299), (1300, 1999), (7000, 7999), (12000, 12999)];

		// Act
		List<NetTillerLogEventRange> rows = [.. extents.Select(extent => Assert.Single(NetTillerLogEvents.Ranges, range => range.First == extent.First && range.Last == extent.Last))];

		// Assert
		Assert.All(rows, static row => Assert.Equal(("reserved for packages", LogEventOwner.Plugin), (row.Holder, row.Owner)));
	}

	/// <summary>
	/// Verifies that the block from 10000 to 10999 is named for the feature model and belongs to this assembly.
	/// </summary>
	[Fact]
	public void Ranges_NameTheFeaturesBlock_AndItBelongsToThisAssembly()
	{
		// Arrange
		NetTillerLogEventRange block = Assert.Single(NetTillerLogEvents.Ranges, static range => range.First == 10000);

		// Assert
		Assert.Equal((10999, LogEventOwner.Core), (block.Last, block.Owner));
		Assert.StartsWith("Features", block.Area, StringComparison.Ordinal);
		Assert.DoesNotContain("Plugin", block.Area, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the id of the log message of a call to a gate or to a guard that did not answer within its time bound is pinned: inside the governance block, next to the ids that are already there, with a name of its own and at Warning.
	/// </summary>
	[Fact]
	public void TheGovernanceCallTimeout_HasItsPinnedId_InsideTheGovernanceBlock()
	{
		// Arrange
		NetTillerLogEventRange block = Assert.Single(NetTillerLogEvents.Ranges, static range => range.First == 11000);
		LogMessage message = Assert.Single(Messages(), static message => message.EventId == 11020);

		// Assert
		Assert.Equal(11020, NetTillerLogEvents.Governance.CALL_TIMED_OUT);
		Assert.InRange(NetTillerLogEvents.Governance.CALL_TIMED_OUT, block.First, block.Last);
		Assert.Equal(LogEventOwner.Core, block.Owner);
		Assert.Equal("GovernanceCallTimedOut", message.EventName);
		Assert.Equal(LogLevel.Warning, message.Level);
		Assert.Contains("11020", block.Holder, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the ids the registry names are the ids the messages use: a constant of the registry is used by exactly one message.
	/// </summary>
	[Fact]
	public void RegistryConstants_AreUsedByExactlyOneMessageEach()
	{
		// Arrange
		List<LogMessage> messages = Messages();
		List<int> constants =
		[
			.. typeof(NetTillerLogEvents).GetNestedTypes(BindingFlags.NonPublic | BindingFlags.Public)
				.SelectMany(static type => type.GetFields(BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public))
				.Where(static field => field is { IsLiteral: true } && field.FieldType == typeof(int))
				.Select(static field => (int)field.GetRawConstantValue()!),
		];

		// Act and Assert
		Assert.NotEmpty(constants);
		Assert.All(constants, id => Assert.Single(messages, message => message.EventId == id));
	}

	/// <summary>
	/// Verifies that every template is fixed text with simple, PascalCase placeholders, that each placeholder names a parameter, and that every parameter is used.
	/// </summary>
	[Fact]
	public void Templates_AreFixedText_WithPlaceholdersThatMatchTheParameters()
	{
		// Arrange
		List<LogMessage> messages = Messages();

		// Act and Assert
		foreach (LogMessage message in messages)
		{
			Assert.False(string.IsNullOrWhiteSpace(message.Message), $"{message.Name} has no template.");
			Assert.True(message.Message.Length <= 600, $"{message.Name}: the template is {message.Message.Length} characters.");
			Assert.DoesNotContain('\n', message.Message);
			Assert.DoesNotContain('\r', message.Message);
			Assert.DoesNotContain("{{", message.Message, StringComparison.Ordinal);

			List<string> placeholders = [.. _placeholder.Matches(message.Message).Select(static match => match.Groups[1].Value)];
			Assert.All(placeholders, name => Assert.True(_pascalCase.IsMatch(name), $"{message.Name}: the placeholder '{{{name}}}' is not a plain PascalCase name (no format strings, no indexes)."));

			HashSet<string> parameterNames = new(message.TemplateParameters.Select(static parameter => parameter.Name!), StringComparer.OrdinalIgnoreCase);
			Assert.All(placeholders, name => Assert.True(parameterNames.Contains(name), $"{message.Name}: the placeholder '{{{name}}}' has no parameter."));
			HashSet<string> used = new(placeholders, StringComparer.OrdinalIgnoreCase);
			Assert.All(parameterNames, name => Assert.True(used.Contains(name), $"{message.Name}: the parameter '{name}' is not used by the template."));
			Assert.Equal(placeholders.Count, placeholders.Distinct(StringComparer.Ordinal).Count());
		}
	}

	/// <summary>
	/// Verifies the shape of every message method: internal, static, <see langword="void"/>, with the logger as the first parameter.
	/// </summary>
	[Fact]
	public void Methods_AreInternalStaticVoid_WithTheLoggerFirst()
	{
		// Arrange
		List<LogMessage> messages = Messages();

		// Act and Assert
		Assert.All(messages, message =>
		{
			Assert.True(message.Info.IsStatic, $"{message.Name} is not static.");
			Assert.Equal(typeof(void), message.Info.ReturnType);
			Assert.True(message.Info.IsAssembly, $"{message.Name} is not internal.");
			Assert.True(message.Parameters.Length > 0 && message.Parameters[0].ParameterType == typeof(ILogger), $"{message.Name}: the first parameter is not the logger.");
			Assert.Equal(1, message.Parameters.Count(static parameter => parameter.ParameterType == typeof(ILogger)));
		});
	}

	/// <summary>
	/// Verifies that no message takes an exception: an exception is described with the fields of a <see cref="DeviceFailureDiagnostic"/>, so its text cannot reach a logger through a message.
	/// </summary>
	[Fact]
	public void NoMessage_TakesAnException()
	{
		// Arrange
		List<LogMessage> messages = Messages();

		// Act and Assert
		Assert.All(messages, message => Assert.DoesNotContain(message.Parameters, static parameter => typeof(Exception).IsAssignableFrom(parameter.ParameterType)));
	}

	/// <summary>
	/// Verifies that at Information or above a parameter is an enumeration, a number, a boolean, a GUID or a bounded string, and that no parameter is named like a secret, a command, device text, a host or an exception message.
	/// </summary>
	[Fact]
	public void AtInformationOrAbove_ParametersAreBounded_AndNeverNamedLikeDeviceTextOrSecrets()
	{
		// Arrange
		List<LogMessage> messages = [.. Messages().Where(static message => message.Level >= LogLevel.Information)];

		// Act and Assert
		Assert.NotEmpty(messages);
		foreach (LogMessage message in messages)
		{
			string[] exempt = _endpointExemptions.TryGetValue(message.Method, out string[]? names) ? names : [];
			string[] boundedStrings = _boundedStringExemptions.TryGetValue(message.Method, out string[]? strings) ? strings : [];
			foreach (ParameterInfo parameter in message.TemplateParameters)
			{
				string name = parameter.Name!;
				if (exempt.Contains(name, StringComparer.Ordinal))
				{
					continue;
				}

				Assert.False(_forbiddenAtInformation.IsMatch(name), $"{message.Name} ({message.Level}): the parameter '{name}' is named like text a device or a secret could supply.");
				bool bounded = parameter.ParameterType != typeof(string) || _boundedStringParameters.Contains(name) || boundedStrings.Contains(name, StringComparer.Ordinal);
				Assert.True(bounded, $"{message.Name} ({message.Level}): the string parameter '{name}' is not one of the bounded ones ({string.Join(", ", _boundedStringParameters.Order(StringComparer.Ordinal))}). Parameters: {ParametersOf(message)}.");
			}
		}
	}

	/// <summary>
	/// Verifies that at no level does a parameter carry a name that suggests a secret.
	/// </summary>
	[Fact]
	public void AtAnyLevel_NoParameterIsNamedLikeASecret()
	{
		// Arrange
		List<LogMessage> messages = Messages();

		// Act and Assert
		Assert.All(messages, message => Assert.All(message.TemplateParameters, parameter =>
			Assert.False(_secretLike.IsMatch(parameter.Name!), $"{message.Name}: the parameter '{parameter.Name}' is named like a secret.")));
	}

	/// <summary>
	/// Verifies that the endpoint exemption is the narrow one it was meant to be: one method, at Warning, and nothing else names a host above Debug.
	/// </summary>
	[Fact]
	public void TheEndpointExemption_CoversOnlyTheAbandonedCloseWarning()
	{
		// Arrange
		List<LogMessage> aboveDebug = [.. Messages().Where(static message => message.Level > LogLevel.Debug)];

		// Act
		List<string> namingAHost = [.. aboveDebug.Where(static message => message.TemplateParameters.Any(static parameter => string.Equals(parameter.Name, "host", StringComparison.Ordinal))).Select(static message => message.Method)];

		// Assert
		Assert.Equal(["SessionCloseAbandoned"], namingAHost);
		Assert.Equal(LogLevel.Warning, Assert.Single(aboveDebug, static message => message.Method == "SessionCloseAbandoned").Level);
		Assert.Equal(_endpointExemptions.Keys.Order(StringComparer.Ordinal), namingAHost.Order(StringComparer.Ordinal));
	}

	/// <summary>
	/// Verifies that the messages of the operation lifecycle are all Debug: a failure is thrown to the caller, which owns reporting it, so reporting it again above Debug would report every failure twice.
	/// </summary>
	[Fact]
	public void OperationLifecycleMessages_AreDebug()
	{
		// Arrange
		List<LogMessage> lifecycle = [.. Messages().Where(static message => message.EventId is >= 9000 and <= 9099)];

		// Act and Assert
		Assert.Equal(3, lifecycle.Count);
		Assert.All(lifecycle, static message => Assert.Equal(LogLevel.Debug, message.Level));
	}

	/// <summary>
	/// Verifies, over the sources, that nothing in <c>NetTiller.Core</c> logs through the extension methods of <see cref="ILogger"/> (<c>LogDebug</c>, <c>LogError</c>, <c>logger.Log(...)</c>) or <c>LoggerMessage.Define</c>:
	/// every message is a source-generated method that the tests above judge.
	/// </summary>
	[Fact]
	public void Sources_LogOnlyThroughGeneratedMessages()
	{
		// Arrange
		string root = ContractSources.ProductDirectory;
		string[] skipped = ["Protocol", "Templates", "obj", "bin"];
		Regex direct = DirectLoggingPattern();

		// Act
		List<string> offenders =
		[
			.. Directory.EnumerateFiles(root, "*.cs", SearchOption.AllDirectories)
				.Where(path => !Path.GetRelativePath(root, path).Split(Path.DirectorySeparatorChar).Any(segment => skipped.Contains(segment, StringComparer.Ordinal)))
				.Where(path => direct.IsMatch(File.ReadAllText(path)))
				.Select(path => Path.GetRelativePath(root, path)),
		];

		// Assert
		Assert.Empty(offenders);
	}

	/// <summary>
	/// Verifies that the blocks of the registry are the ones that are pinned, in order: the first id, the last id and the owner of every block, so a block cannot move, shrink, grow or change hands without this table changing.
	/// </summary>
	[Fact]
	public void Ranges_ArePinned_ByFirstId_LastId_AndOwner()
	{
		// Arrange
		(int First, int Last, LogEventOwner Owner)[] actual = [.. NetTillerLogEvents.Ranges.Select(static range => (range.First, range.Last, range.Owner))];

		// Assert
		Assert.Equal(_pinnedRanges, actual);
	}

	/// <summary>
	/// Verifies that every event id that exists is still the id that the table pins, so a dashboard or an alert rule that filters on an id keeps working.
	/// </summary>
	[Fact]
	public void EventIds_OfTheRegistry_AreUnchanged()
	{
		// Arrange
		Dictionary<string, int> actual = new(StringComparer.Ordinal);
		foreach (Type type in typeof(NetTillerLogEvents).GetNestedTypes(BindingFlags.NonPublic | BindingFlags.Public))
		{
			foreach (FieldInfo field in type.GetFields(BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public).Where(static field => field is { IsLiteral: true } && field.FieldType == typeof(int)))
			{
				actual[type.Name + "." + field.Name] = (int)field.GetRawConstantValue()!;
			}
		}

		// Act and Assert
		Assert.All(_pinnedEventIds, pinned => Assert.Equal(pinned.Value, actual.GetValueOrDefault(pinned.Key, -1)));
	}

	/// <summary>
	/// Verifies that the retired id 1002 (the connect retry message, which moved to the block of the resilience package) is held by no constant of the registry and by no log message of this assembly, so the id is never reused
	/// for another event while a dashboard or an alert rule may still filter on it.
	/// </summary>
	[Fact]
	public void TheRetiredEventId_1002_IsUsedByNoConstantAndNoLogMessage()
	{
		// Arrange
		const int retired = 1002;
		List<string> constants =
		[
			.. typeof(NetTillerLogEvents).GetNestedTypes(BindingFlags.NonPublic | BindingFlags.Public)
				.SelectMany(static type => type.GetFields(BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public), static (type, field) => (type, field))
				.Where(static pair => pair.field is { IsLiteral: true } && pair.field.FieldType == typeof(int) && (int)pair.field.GetRawConstantValue()! == retired)
				.Select(static pair => pair.type.Name + "." + pair.field.Name),
		];

		// Act
		List<string> messages = [.. Messages().Where(static message => message.EventId == retired).Select(static message => message.Name)];

		// Assert
		Assert.Empty(constants);
		Assert.Empty(messages);
		Assert.Contains(NetTillerLogEvents.Ranges, static range => range.Owner == LogEventOwner.Core && range.First <= retired && retired <= range.Last);
	}

	/// <summary>
	/// Verifies that no block of the registry reaches the region of the packages, so a package block from that region can never meet a block of this assembly or a block that is set aside for a plugin.
	/// </summary>
	[Fact]
	public void TheBlocksOfTheRegistry_LieBelowTheRegionOfThePackages()
	{
		// Assert
		Assert.All(NetTillerLogEvents.Ranges, static range => Assert.True(range.Last < PACKAGE_REGION_FIRST, $"The block '{range.Area}' reaches {range.Last}, which is in the region of the packages."));
	}

	/// <summary>
	/// Verifies that the blocks that a package can see are exactly the blocks that this assembly owns, as plain ranges: no row that is set aside for a plugin, and no owner or holder of the internal registry.
	/// </summary>
	[Fact]
	public void LogEventBlocks_Core_IsTheCoreRowsOfTheRegistry_AsPlainRanges()
	{
		// Arrange
		LogEventRange[] expected = [.. NetTillerLogEvents.Ranges.Where(static range => range.Owner == LogEventOwner.Core).Select(static range => new LogEventRange(range.Area, range.First, range.Last))];

		// Act
		IReadOnlyList<LogEventRange> core = LogEventBlocks.Core;

		// Assert
		Assert.Equal(_pinnedRanges.Count(static pinned => pinned.Owner == LogEventOwner.Core), core.Count);
		Assert.Equal(expected, core);
		Assert.All(core, static block => Assert.Equal(typeof(LogEventRange), block.GetType()));
		Assert.IsNotType<LogEventRange[]>(core);
		Assert.Same(core, LogEventBlocks.Core);
	}

	/// <summary>
	/// Verifies that a block that shares an id with a block of this assembly is refused with the fixed text, wherever it touches the block. A block inside the block (the whole block, its first id, its last id, the inside) is refused with that text alone, because no package
	/// can hold an id there. A block that runs over an edge, or over both, is refused with that text first and may also meet a block that a package reserved in the plugin row next to it, so the only other reason that is allowed is the one for a reserved block.
	/// </summary>
	[Fact]
	public void Check_RefusesAnyBlock_ThatSharesAnIdWithACoreBlock_WithTheFixedText()
	{
		Assert.NotEmpty(LogEventBlocks.Core);
		foreach (LogEventRange core in LogEventBlocks.Core)
		{
			// Arrange
			LogEventRange[] inside =
			[
				ProbeBlock(core.First, core.Last),
				ProbeBlock(core.First, core.First),
				ProbeBlock(core.Last, core.Last),
				ProbeBlock(core.First + 1, core.Last - 1),
			];
			LogEventRange[] straddling =
			[
				ProbeBlock(core.First - 5, core.First),
				ProbeBlock(core.Last, core.Last + 5),
				ProbeBlock(core.First - 5, core.Last + 5),
			];

			// Act and Assert
			foreach (LogEventRange probe in inside)
			{
				string[] violations = [.. LogEventBlocks.Check(OWNER_ONE, probe)];
				Assert.True(violations.SequenceEqual([LogEventBlocks.OVERLAPS_CORE_MESSAGE]), $"'{core.Area}' ({core.First}-{core.Last}): the block {probe.First}-{probe.Last}, inside the block, was not refused with the text of the overlap with a block of this assembly alone.");
			}

			foreach (LogEventRange probe in straddling)
			{
				string[] violations = [.. LogEventBlocks.Check(OWNER_ONE, probe)];
				bool refused = violations.Length > 0 && violations[0] == LogEventBlocks.OVERLAPS_CORE_MESSAGE && violations.Skip(1).All(static violation => violation == LogEventBlocks.OVERLAPS_RESERVED_MESSAGE);
				Assert.True(refused, $"'{core.Area}' ({core.First}-{core.Last}): the block {probe.First}-{probe.Last} was not refused first with the text of the overlap with a block of this assembly.");
			}
		}
	}

	/// <summary>
	/// Verifies that an id that a message of this assembly uses cannot be taken by a package: a block of that one id is refused, so the ids that exist are covered by the refusal and not only the blocks around them.
	/// </summary>
	[Fact]
	public void Check_RefusesTheIdOfEveryMessageOfTheCore()
	{
		// Arrange
		List<LogMessage> messages = Messages();

		// Act and Assert
		Assert.NotEmpty(messages);
		Assert.All(messages, message => Assert.Equal([LogEventBlocks.OVERLAPS_CORE_MESSAGE], LogEventBlocks.Check(OWNER_TWO, ProbeBlock(message.EventId, message.EventId))));
	}

	/// <summary>
	/// Verifies that the rows that are set aside for plugin packages are not blocks of this assembly: a package reserves a block inside every row without a refusal, which is how the packages that exist take over the rows that carry their name, and a block that runs from a block
	/// of this assembly into the block that was reserved in the row next to it is refused for both reasons. The reserved block is narrow and in the middle of its row, so that the rest of the row stays free for the other tests of the process.
	/// </summary>
	[Fact]
	public void Check_AcceptsABlockInsideAPluginRow_AndRefusesOneThatRunsIntoACoreBlock()
	{
		// Arrange
		List<NetTillerLogEventRange> rows = [.. NetTillerLogEvents.Ranges.Where(static range => range.Owner == LogEventOwner.Plugin)];
		int spanning = 0;

		// Act and Assert
		Assert.NotEmpty(rows);
		foreach (NetTillerLogEventRange row in rows)
		{
			int middle = row.First + ((row.Last - row.First) / 2);
			LogEventRange interior = ProbeBlock(middle, middle + 9);
			Assert.Empty(LogEventBlocks.Check(OWNER_PLUGINS, interior));

			foreach (LogEventRange core in LogEventBlocks.Core.Where(neighbour => neighbour.Last + 1 == row.First || row.Last + 1 == neighbour.First))
			{
				LogEventRange across = core.Last < row.First ? ProbeBlock(core.Last, interior.Last) : ProbeBlock(interior.First, core.First);
				Assert.Equal([LogEventBlocks.OVERLAPS_CORE_MESSAGE, LogEventBlocks.OVERLAPS_RESERVED_MESSAGE], LogEventBlocks.Check(OWNER_TWO, across));
				spanning++;
			}
		}

		Assert.True(spanning > 0, "No plugin row has a block of this assembly next to it.");
	}

	/// <summary>
	/// Verifies that a block from the region of the packages is accepted and recorded under its owner, and that the registry holds it once.
	/// </summary>
	[Fact]
	public void Check_AcceptsABlock_InTheRegionOfThePackages_AndRecordsItOnce()
	{
		// Arrange
		LogEventRange block = ProbeBlock(19950, 19959);

		// Act
		IReadOnlyList<string> first = LogEventBlocks.Check(OWNER_ONE, block);
		IReadOnlyList<string> second = LogEventBlocks.Check(OWNER_ONE, block);

		// Assert
		Assert.Empty(first);
		Assert.Empty(second);
		Assert.Single(LogEventBlocks.Reserved(), static entry => entry.Owner == OWNER_ONE && entry.Block.First == 19950 && entry.Block.Last == 19959);
	}

	/// <summary>
	/// Verifies that a block that shares an id with a block that a package reserved earlier is refused with the fixed text, whichever way the two overlap (either edge, the inside, a block that holds it, the same block, a single shared id), and that the owner of the first block is refused too when it asks for another block that overlaps.
	/// </summary>
	[Fact]
	public void Check_RefusesAnyBlock_ThatSharesAnIdWithAReservedBlock_WithTheFixedText()
	{
		// Arrange
		Assert.Empty(LogEventBlocks.Check(OWNER_ONE, ProbeBlock(19800, 19899)));
		LogEventRange[] probes =
		[
			ProbeBlock(19790, 19800),
			ProbeBlock(19899, 19910),
			ProbeBlock(19800, 19899),
			ProbeBlock(19820, 19830),
			ProbeBlock(19790, 19910),
			ProbeBlock(19800, 19800),
			ProbeBlock(19899, 19899),
		];

		// Act and Assert
		foreach (LogEventRange probe in probes)
		{
			string[] violations = [.. LogEventBlocks.Check(OWNER_TWO, probe)];
			Assert.True(violations.SequenceEqual([LogEventBlocks.OVERLAPS_RESERVED_MESSAGE]), $"The block {probe.First}-{probe.Last} was not refused with the text of the overlap with a reserved block.");
		}

		Assert.Equal([LogEventBlocks.OVERLAPS_RESERVED_MESSAGE], LogEventBlocks.Check(OWNER_ONE, ProbeBlock(19850, 19910)));
	}

	/// <summary>
	/// Verifies that a block that touches a block of this assembly and a block that a package reserved gets both refusals, the one for this assembly first. Both come from blocks that can never change hands: the block of this assembly is the first one of the registry, and the reserved
	/// block sits at the edge of the plugin row that follows it, which this assembly must not use (space that is not in a row would be free for this assembly to take later, and a reservation there would then refuse a block that this test needs to be free).
	/// </summary>
	[Fact]
	public void Check_GivesBothRefusals_ForABlockThatOverlapsACoreBlockAndAReservedOne()
	{
		// Arrange
		LogEventRange core = LogEventBlocks.Core[0];
		NetTillerLogEventRange row = NetTillerLogEvents.Ranges.Single(range => range.Owner == LogEventOwner.Plugin && range.First == core.Last + 1);
		Assert.Empty(LogEventBlocks.Check(OWNER_TWO, ProbeBlock(row.First, row.First + 9)));

		// Act
		IReadOnlyList<string> violations = LogEventBlocks.Check(OWNER_THREE, ProbeBlock(core.Last - 9, row.First + 4));

		// Assert
		Assert.Equal([LogEventBlocks.OVERLAPS_CORE_MESSAGE, LogEventBlocks.OVERLAPS_RESERVED_MESSAGE], violations);
	}

	/// <summary>
	/// Verifies that blocks that touch without sharing an id are accepted: the block below and the block above a reserved block, which is how a package takes the next free block.
	/// </summary>
	[Fact]
	public void Check_AcceptsBlocks_ThatAreAdjacentButDisjoint()
	{
		// Arrange
		Assert.Empty(LogEventBlocks.Check(OWNER_ONE, ProbeBlock(19710, 19719)));

		// Act
		IReadOnlyList<string> below = LogEventBlocks.Check(OWNER_TWO, ProbeBlock(19700, 19709));
		IReadOnlyList<string> above = LogEventBlocks.Check(OWNER_THREE, ProbeBlock(19720, 19729));

		// Assert
		Assert.Empty(below);
		Assert.Empty(above);
	}

	/// <summary>
	/// Verifies that a reservation that is made again with the same owner and the same ids is accepted and changes nothing, so a test that checks its block in every test, or in a second run of the process, is not refused by its own earlier check.
	/// </summary>
	[Fact]
	public void Check_AcceptsTheSameReservationAgain_FromTheSameOwner()
	{
		// Arrange
		LogEventRange block = ProbeBlock(19730, 19739);
		Assert.Empty(LogEventBlocks.Check(OWNER_ONE, block));

		// Act
		IReadOnlyList<string> again = LogEventBlocks.Check(OWNER_ONE, ProbeBlock(19730, 19739));
		IReadOnlyList<string> byAnother = LogEventBlocks.Check(OWNER_TWO, block);

		// Assert
		Assert.Empty(again);
		Assert.Equal([LogEventBlocks.OVERLAPS_RESERVED_MESSAGE], byAnother);
		Assert.Single(LogEventBlocks.Reserved(), static entry => entry.Block.First == 19730 && entry.Block.Last == 19739);
	}

	/// <summary>
	/// Verifies that a refused block is not recorded: a block that overlaps only the refused request, and nothing that was reserved, is accepted afterwards.
	/// </summary>
	[Fact]
	public void Check_DoesNotRecordARefusedBlock()
	{
		// Arrange
		Assert.Empty(LogEventBlocks.Check(OWNER_ONE, ProbeBlock(19740, 19759)));
		Assert.Equal([LogEventBlocks.OVERLAPS_RESERVED_MESSAGE], LogEventBlocks.Check(OWNER_TWO, ProbeBlock(19750, 19779)));

		// Act
		IReadOnlyList<string> violations = LogEventBlocks.Check(OWNER_THREE, ProbeBlock(19760, 19779));

		// Assert
		Assert.Empty(violations);
		Assert.DoesNotContain(LogEventBlocks.Reserved(), static entry => entry.Block.First == 19750);
	}

	/// <summary>
	/// Verifies that an owner that is not a name is refused with an exception, and so is a block that is not there: the reservation is a call of a package author, and a call that cannot mean anything fails at once.
	/// </summary>
	[Fact]
	public void Check_WithoutAnOwnerOrABlock_Throws()
	{
		// Arrange
		LogEventRange block = ProbeBlock(19990, 19991);

		// Act and Assert
		Assert.Throws<ArgumentNullException>("owner", () => LogEventBlocks.Check(null!, block));
		Assert.Throws<ArgumentException>("owner", () => LogEventBlocks.Check(string.Empty, block));
		Assert.Throws<ArgumentException>("owner", () => LogEventBlocks.Check("   ", block));
		Assert.Throws<ArgumentNullException>("block", () => LogEventBlocks.Check(OWNER_ONE, null!));
		Assert.DoesNotContain(LogEventBlocks.Reserved(), static entry => entry.Block.First == 19990);
	}

	/// <summary>
	/// Verifies the order of the checks of the arguments: a call with neither a usable owner nor a block is reported for the owner, with the kind of exception that the owner calls for, and not for the block.
	/// </summary>
	[Fact]
	public void Check_WithNeitherAnOwnerNorABlock_ReportsTheOwnerFirst()
	{
		// Act and Assert
		Assert.Throws<ArgumentException>("owner", () => LogEventBlocks.Check(string.Empty, null!));
		Assert.Throws<ArgumentException>("owner", () => LogEventBlocks.Check("   ", null!));
		Assert.Throws<ArgumentNullException>("owner", () => LogEventBlocks.Check(null!, null!));
	}

	/// <summary>
	/// Verifies that the owner is compared as it is written: two owners that differ only in case are two owners, so the owner that asks for the same ids in the other case is refused as a package that comes second, and the first owner is still accepted.
	/// </summary>
	[Fact]
	public void Check_ComparesTheOwnerAsWritten_SoAnOwnerInAnotherCaseIsAnotherOwner()
	{
		// Arrange
		Assert.Empty(LogEventBlocks.Check("Hygiene.Case.Owner", ProbeBlock(19960, 19969)));

		// Act
		IReadOnlyList<string> otherCase = LogEventBlocks.Check("hygiene.case.owner", ProbeBlock(19960, 19969));
		IReadOnlyList<string> sameCase = LogEventBlocks.Check("Hygiene.Case.Owner", ProbeBlock(19960, 19969));

		// Assert
		Assert.Equal([LogEventBlocks.OVERLAPS_RESERVED_MESSAGE], otherCase);
		Assert.Empty(sameCase);
	}

	/// <summary>
	/// Verifies, round after round, that many packages that reserve overlapping blocks at the same moment are decided one by one: in every round exactly one is accepted and recorded, and every other one is refused with the fixed text. A round has its own ids, so a block that was
	/// accepted in an earlier round never decides a later one, and a check that reads the reservations outside the lock that guards the write is caught in the rounds in which two threads read before either writes.
	/// </summary>
	[Fact]
	public async Task Check_UnderContention_AcceptsExactlyOneOfManyOverlappingBlocks()
	{
		for (int round = 0; round < ROUNDS; round++)
		{
			// Arrange
			int first = OVERLAPPING_ROUNDS_FIRST + (2 * round);

			// Act
			IReadOnlyList<string>[] results = await ContendAsync(contender => ($"{CONTENDER_PREFIX}{round}.{contender}", ProbeBlock(first, first + (contender % 2))));

			// Assert
			int accepted = results.Count(static result => result.Count == 0);
			Assert.True(accepted == 1, $"Round {round}: {accepted} of {CONTENDERS} overlapping blocks were accepted, not one.");
			Assert.All(results.Where(static result => result.Count != 0), static result => Assert.Equal([LogEventBlocks.OVERLAPS_RESERVED_MESSAGE], result));
			int recorded = LogEventBlocks.Reserved().Count(entry => entry.Block.First == first);
			Assert.True(recorded == 1, $"Round {round}: {recorded} blocks were recorded for the ids {first} to {first + 1}, not one.");
		}
	}

	/// <summary>
	/// Verifies, round after round, that the same reservation made by many threads at the same moment is accepted for every one of them and recorded once. A round has its own id, so only the first check of a round can record the block, and a check that reads the reservations
	/// outside the lock that guards the write is caught in the rounds in which two threads read before either writes.
	/// </summary>
	[Fact]
	public async Task Check_UnderContention_AcceptsTheSameReservationForEveryThread_AndRecordsItOnce()
	{
		for (int round = 0; round < ROUNDS; round++)
		{
			// Arrange
			int id = SAME_BLOCK_ROUNDS_FIRST + round;

			// Act
			IReadOnlyList<string>[] results = await ContendAsync(_ => (OWNER_THREE, ProbeBlock(id, id)));

			// Assert
			Assert.True(results.All(static result => result.Count == 0), $"Round {round}: a thread was refused the block that its owner reserved.");
			int recorded = LogEventBlocks.Reserved().Count(entry => entry.Block.First == id && entry.Block.Last == id);
			Assert.True(recorded == 1, $"Round {round}: the block {id} was recorded {recorded} times, not once.");
		}
	}

	/// <summary>
	/// Verifies, over everything that was reserved in this process, that no reserved block shares an id with a block of this assembly or with another reserved block.
	/// </summary>
	[Fact]
	public void ReservedBlocks_OfTheProcess_NeverShareAnIdWithACoreBlockOrWithEachOther()
	{
		// Arrange
		Assert.Empty(LogEventBlocks.Check(OWNER_ONE, ProbeBlock(19980, 19989)));

		// Act
		IReadOnlyList<(string Owner, LogEventRange Block)> reserved = LogEventBlocks.Reserved();

		// Assert
		Assert.NotEmpty(reserved);
		for (int index = 0; index < reserved.Count; index++)
		{
			LogEventRange block = reserved[index].Block;
			Assert.DoesNotContain(LogEventBlocks.Core, core => core.Overlaps(block));
			for (int other = index + 1; other < reserved.Count; other++)
			{
				Assert.False(block.Overlaps(reserved[other].Block), $"The blocks {block.First}-{block.Last} and {reserved[other].Block.First}-{reserved[other].Block.Last} were both reserved and share an id.");
			}
		}
	}

	private static LogEventRange ProbeBlock(int first, int last) => new("Hygiene probe", first, last);

	/// <summary>Runs one reservation on each of a set of dedicated threads that start at the same moment, and returns what each one was told.</summary>
	/// <param name="reservation">The owner and the block that thread number <c>n</c> reserves.</param>
	/// <returns>The violations that each thread got, by thread number.</returns>
	private static async Task<IReadOnlyList<string>[]> ContendAsync(Func<int, (string Owner, LogEventRange Block)> reservation)
	{
		using Barrier barrier = new(CONTENDERS);
		Task<IReadOnlyList<string>>[] contenders = [.. Enumerable.Range(0, CONTENDERS).Select(contender => Task.Factory.StartNew(
			() =>
			{
				(string owner, LogEventRange block) = reservation(contender);
				return barrier.SignalAndWait(_contentionTimeout) ? LogEventBlocks.Check(owner, block) : throw new TimeoutException("The threads did not all reach the barrier.");
			},
			CancellationToken.None,
			TaskCreationOptions.LongRunning,
			TaskScheduler.Default))];

		return await Task.WhenAll(contenders).WaitAsync(_contentionTimeout, TestContext.Current.CancellationToken);
	}

	[GeneratedRegex(@"\b\w*[lL]ogger\w*\??\s*\.\s*Log(Trace|Debug|Information|Warning|Error|Critical)?\s*[(<]|\bLoggerMessage\s*\.\s*Define\b", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 2000)]
	private static partial Regex DirectLoggingPattern();
}
