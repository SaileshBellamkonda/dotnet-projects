// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests that the authoring surface of a driver is exactly what a driver in another assembly needs: the commit plan and the rejection record as public types, the session-run wrappers and the flows of the facade as protected
/// members of the driver base class, two protected internal hooks, three promotions, the two detection priorities, the two owner-taking platform-data forms and the four descriptor checks that a package validates its own
/// records with, and that nothing else of the engine became visible with them.
/// </summary>
/// <remarks>
/// The members are pinned by name, shape and access on purpose, with literal expectations: widening the surface later is not a breaking change while narrowing it is. The session members that a wrapper calls, the reply record, the
/// facade type and the option-based entry points of the built-in drivers stay internal.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DriverSpiSurfaceTests
{
	private const BindingFlags DECLARED = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

	private static readonly Assembly _core = typeof(NetTillerClient).Assembly;

	private static string AccessOf(MethodBase method)
	{
		if (method.IsPublic)
		{
			return "public";
		}

		if (method.IsFamilyOrAssembly)
		{
			return "protected internal";
		}

		if (method.IsFamily)
		{
			return "protected";
		}

		if (method.IsFamilyAndAssembly)
		{
			return "private protected";
		}

		return method.IsAssembly ? "internal" : "private";
	}

	private static MethodInfo Method(Type type, string name, bool isStatic) =>
		Assert.Single(type.GetMethods(DECLARED), method => method.Name == name && method.IsStatic == isStatic);

	private static string[] PublicMemberNames(Type type) =>
		[
			.. type.GetMembers(BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.DeclaredOnly)
				.Where(static member => member is ConstructorInfo
					|| (member is MethodInfo method && !method.IsSpecialName)
					|| member is PropertyInfo
					|| member is FieldInfo
					|| member is EventInfo)
				.Select(static member => member.Name)
				.Order(StringComparer.Ordinal),
		];

	private static string[] NamesWithAccess(Type type, string access, bool isStatic) =>
		[
			.. type.GetMembers(DECLARED)
				.Where(static member => member is ConstructorInfo
					|| (member is MethodInfo method && !method.IsSpecialName)
					|| member is PropertyInfo
					|| member is FieldInfo
					|| member is EventInfo)
				.Where(member => AccessOfMember(member) == access && IsStaticMember(member) == isStatic)
				.Select(static member => member.Name)
				.Order(StringComparer.Ordinal),
		];

	private static string AccessOfMember(MemberInfo member) => member switch
	{
		MethodBase method => AccessOf(method),
		PropertyInfo property => MostAccessible(property.GetMethod, property.SetMethod),
		FieldInfo field => field.IsPublic ? "public" : field.IsFamilyOrAssembly ? "protected internal" : field.IsFamily ? "protected" : field.IsFamilyAndAssembly ? "private protected" : field.IsAssembly ? "internal" : "private",
		EventInfo changed => AccessOf(changed.AddMethod!),
		_ => throw new NotSupportedException("Not a member the surface tests look at."),
	};

	private static string MostAccessible(MethodInfo? first, MethodInfo? second)
	{
		string[] order = ["private", "private protected", "internal", "protected", "protected internal", "public"];
		return order[Math.Max(first is null ? 0 : Array.IndexOf(order, AccessOf(first)), second is null ? 0 : Array.IndexOf(order, AccessOf(second)))];
	}

	private static bool IsStaticMember(MemberInfo member) => member switch
	{
		MethodBase method => method.IsStatic,
		PropertyInfo property => (property.GetMethod ?? property.SetMethod)!.IsStatic,
		FieldInfo field => field.IsStatic,
		EventInfo changed => changed.AddMethod!.IsStatic,
		_ => false,
	};

	private static string[] ValuesOf<TEnum>()
		where TEnum : struct, Enum =>
		[.. Enum.GetValues<TEnum>().Select(static value => $"{value}={Convert.ToInt32(value, CultureInfo.InvariantCulture)}")];

	private static string TypeName(Type type)
	{
		if (type.IsGenericParameter)
		{
			return type.Name;
		}

		if (Nullable.GetUnderlyingType(type) is { } inner)
		{
			return TypeName(inner) + "?";
		}

		if (!type.IsGenericType)
		{
			return type == typeof(string) ? "string" : type == typeof(bool) ? "bool" : type == typeof(int) ? "int" : type == typeof(void) ? "void" : type.Name;
		}

		return type.Name[..type.Name.IndexOf('`', StringComparison.Ordinal)] + "<" + string.Join(", ", type.GetGenericArguments().Select(TypeName)) + ">";
	}

	private static string SignatureOf(MethodInfo method)
	{
		string generic = method.IsGenericMethodDefinition ? "<" + string.Join(", ", method.GetGenericArguments().Select(static argument => argument.Name)) + ">" : string.Empty;
		IEnumerable<string> parameters = method.GetParameters().Select(static parameter =>
			TypeName(parameter.ParameterType) + " " + parameter.Name + (parameter.HasDefaultValue ? " = " + (parameter.DefaultValue switch { null => "default", bool flag => flag ? "true" : "false", { } other => other.ToString()! }) : string.Empty));
		return TypeName(method.ReturnType) + " " + method.Name + generic + "(" + string.Join(", ", parameters) + ")";
	}

	private static string[] SignaturesOf(string access, bool isStatic) =>
		[
			.. typeof(DeviceDriver).GetMethods(DECLARED)
				.Where(method => !method.IsSpecialName && AccessOf(method) == access && method.IsStatic == isStatic)
				.Select(static method => SignatureOf(method))
				.Order(StringComparer.Ordinal),
		];

	private static string[] SignaturesIn(Type type, string access) =>
		[
			.. type.GetMethods(DECLARED)
				.Where(method => !method.IsSpecialName && AccessOf(method) == access)
				.Select(static method => SignatureOf(method))
				.Order(StringComparer.Ordinal),
		];

	/// <summary>
	/// Verifies that each type that a driver author builds or reads is public, exported from the assembly of the core, and in the namespace of the drivers.
	/// </summary>
	/// <param name="type">The type.</param>
	[Theory]
	[InlineData(typeof(CommitPlan))]
	[InlineData(typeof(CommitVariant))]
	[InlineData(typeof(RejectedSend))]
	[InlineData(typeof(RejectionCleanup))]
	[InlineData(typeof(DriverOperations))]
	[InlineData(typeof(DescriptorChecks))]
	public void SpiType_IsPublicAndExported(Type type)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(type);

		// Act
		bool exported = _core.GetExportedTypes().Contains(type);

		// Assert
		Assert.True(type.IsPublic);
		Assert.True(exported);
		Assert.Equal(type == typeof(DriverOperations) ? "GoldBull.NetTiller.Core.Features" : "GoldBull.NetTiller.Core.Drivers", type.Namespace);
	}

	/// <summary>
	/// Verifies that the reply record, the facade type and the two helpers behind the descriptor checks stay internal: a driver gets the text of a reply, never the record, reaches the flows through the protected members of the driver
	/// base class, and the four public descriptor checks are the only way to the rules behind them.
	/// </summary>
	/// <param name="typeName">The full name of the type.</param>
	[Theory]
	[InlineData("GoldBull.NetTiller.Core.Drivers.LineReply")]
	[InlineData("GoldBull.NetTiller.Core.Drivers.DescriptorFlows")]
	[InlineData("GoldBull.NetTiller.Core.Drivers.DescriptorErrors")]
	[InlineData("GoldBull.NetTiller.Core.Engine.PatternCheck")]
	public void InternalType_IsNotVisible(string typeName)
	{
		// Act
		Type? type = _core.GetType(typeName);

		// Assert
		Assert.NotNull(type);
		Assert.False(type.IsVisible);
		Assert.DoesNotContain(type, _core.GetExportedTypes());
	}

	/// <summary>
	/// Verifies the public members of the platform-data operations: the owner-taking forms that a package needs to add, replace and remove an extension of a platform (the addition in two forms, with and without the option that attaches only to a platform that a driver answers to), and no other operation.
	/// </summary>
	[Fact]
	public void DriverOperations_PublicMembers_AreTheOwnerTakingExtensionForms()
	{
		// Act
		MemberInfo[] members = [.. typeof(DriverOperations).GetMembers(BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly)];
		string[] signatures = [.. members.OfType<MethodInfo>().Select(static method => $"{method.ReturnType.Name} {method.Name}({string.Join(", ", method.GetParameters().Select(static parameter => $"{parameter.ParameterType.Name} {parameter.Name}"))})").Order(StringComparer.Ordinal)];

		// Assert
		Assert.Equal(4, members.Length);
		Assert.Equal(
			[
				"Void AddExtension(IDriversBuilder builder, String owner, String platform, IPlatformExtension extension)",
				"Void AddExtension(IDriversBuilder builder, String owner, String platform, IPlatformExtension extension, Boolean attachIfPresent)",
				"Void RemoveExtension(IDriversBuilder builder, String owner, String platform, String extensionKey)",
				"Void UpdateExtension(IDriversBuilder builder, String owner, String platform, IPlatformExtension extension)",
			],
			signatures);
		Assert.True(typeof(DriverOperations).IsAbstract && typeof(DriverOperations).IsSealed);
	}

	/// <summary>
	/// Verifies the public members of the descriptor checks: a static class whose public members are exactly the four checks that a package validates its own records with, and no other check of the descriptor.
	/// </summary>
	[Fact]
	public void DescriptorChecks_PublicMembers_AreTheFourChecksOfARecord()
	{
		// Act
		string[] members = PublicMemberNames(typeof(DescriptorChecks));

		// Assert
		Assert.Equal(["Add", "Command", "Copy", "Pattern"], members);
		Assert.True(typeof(DescriptorChecks).IsAbstract && typeof(DescriptorChecks).IsSealed);
	}

	/// <summary>
	/// Verifies the signature of each public check, parameter by parameter: the collection of violations comes first and is the interface, not a list, because an extension is handed a collection, and the checks of a command and of a
	/// pattern treat an absent value as a violation unless the caller says otherwise.
	/// </summary>
	[Fact]
	public void DescriptorChecks_PublicMembers_HaveTheConfirmedSignatures()
	{
		// Act
		string[] signatures = SignaturesIn(typeof(DescriptorChecks), "public");

		// Assert
		string[] expected =
			[
				"void Add(ICollection<PlatformViolation> violations, string path, string message)",
				"void Command(ICollection<PlatformViolation> violations, string path, string command, bool required = true)",
				"void Pattern(ICollection<PlatformViolation> violations, string path, string pattern, RegexOptions options, bool required = true)",
				"IReadOnlyList<T> Copy<T>(IEnumerable<T> source)",
			];
		Assert.Equal(expected.Order(StringComparer.Ordinal), signatures);
	}

	/// <summary>
	/// Verifies that every other member of the descriptor checks stays internal: the other rules of a descriptor, the constants and the helpers are not part of the surface.
	/// </summary>
	[Fact]
	public void DescriptorChecks_EveryOtherMember_IsInternal()
	{
		// Act
		string[] internals = NamesWithAccess(typeof(DescriptorChecks), "internal", isStatic: true);

		// Assert
		Assert.Equal(
			[
				"CopyExtensions", "EXTENSION_KEY_MESSAGE", "HasControlCharacter", "IsExtensionKey", "MAX_EXTENSION_KEY_LENGTH", "MAX_TERMINAL_DIMENSION", "MaxSettle", "Positive", "Settle", "ValidateEach",
			],
			internals);
	}

	/// <summary>
	/// Verifies that the check that adds a violation refuses each argument that is <see langword="null"/>, names it, and adds nothing.
	/// </summary>
	[Fact]
	public void DescriptorChecks_Add_WithANullArgument_ThrowsNamingTheArgument()
	{
		// Arrange
		List<PlatformViolation> violations = [];

		// Act
		ArgumentNullException noViolations = Assert.Throws<ArgumentNullException>(() => DescriptorChecks.Add(null!, "path", "message"));
		ArgumentNullException noPath = Assert.Throws<ArgumentNullException>(() => DescriptorChecks.Add(violations, null!, "message"));
		ArgumentNullException noMessage = Assert.Throws<ArgumentNullException>(() => DescriptorChecks.Add(violations, "path", null!));

		// Assert
		Assert.Equal("violations", noViolations.ParamName);
		Assert.Equal("path", noPath.ParamName);
		Assert.Equal("message", noMessage.ParamName);
		Assert.Empty(violations);
	}

	/// <summary>
	/// Verifies that the check of a command refuses a collection and a path that are <see langword="null"/> before it looks at the command, so a caller that says an absent command is fine still gets the refusal for each of them.
	/// </summary>
	[Fact]
	public void DescriptorChecks_Command_WithANullArgument_ThrowsNamingTheArgument()
	{
		// Arrange
		List<PlatformViolation> violations = [];

		// Act
		ArgumentNullException noViolations = Assert.Throws<ArgumentNullException>(() => DescriptorChecks.Command(null!, "path", "show version"));
		ArgumentNullException noViolationsForAnAbsentCommand = Assert.Throws<ArgumentNullException>(() => DescriptorChecks.Command(null!, "path", null, required: false));
		ArgumentNullException noPath = Assert.Throws<ArgumentNullException>(() => DescriptorChecks.Command(violations, null!, null, required: false));

		// Assert
		Assert.Equal("violations", noViolations.ParamName);
		Assert.Equal("violations", noViolationsForAnAbsentCommand.ParamName);
		Assert.Equal("path", noPath.ParamName);
		Assert.Empty(violations);
	}

	/// <summary>
	/// Verifies that the check of a pattern refuses a collection and a path that are <see langword="null"/> before it looks at the pattern, so a caller that says an absent pattern is fine still gets the refusal for each of them.
	/// </summary>
	[Fact]
	public void DescriptorChecks_Pattern_WithANullArgument_ThrowsNamingTheArgument()
	{
		// Arrange
		List<PlatformViolation> violations = [];

		// Act
		ArgumentNullException noViolations = Assert.Throws<ArgumentNullException>(() => DescriptorChecks.Pattern(null!, "path", "up", RegexOptions.None));
		ArgumentNullException noViolationsForAnAbsentPattern = Assert.Throws<ArgumentNullException>(() => DescriptorChecks.Pattern(null!, "path", null, RegexOptions.None, required: false));
		ArgumentNullException noPath = Assert.Throws<ArgumentNullException>(() => DescriptorChecks.Pattern(violations, null!, null, RegexOptions.None, required: false));

		// Assert
		Assert.Equal("violations", noViolations.ParamName);
		Assert.Equal("violations", noViolationsForAnAbsentPattern.ParamName);
		Assert.Equal("path", noPath.ParamName);
		Assert.Empty(violations);
	}

	/// <summary>
	/// Verifies the copy as far as its documentation promises it: an absent source is an empty list, the copy keeps what the source held when it was taken, so a caller that keeps the source cannot change a record through it, and
	/// the copy is a read-only list, not a mutable one and not an array. The type that holds the copy is not specified and is not pinned.
	/// </summary>
	[Fact]
	public void DescriptorChecks_Copy_OfASource_IsAnIndependentListAndOfNullIsEmpty()
	{
		// Arrange
		List<string> source = ["first", "second"];

		// Act
		IReadOnlyList<string> copy = DescriptorChecks.Copy(source);
		source.Add("third");
		IReadOnlyList<string> none = DescriptorChecks.Copy<string>(null);

		// Assert
		Assert.Equal(["first", "second"], copy);
		Assert.Empty(none);
		Assert.True(copy is not ICollection<string> { IsReadOnly: false });
		Assert.IsNotType<string[]>(copy);
	}

	/// <summary>
	/// Verifies the shape of the commit plan: a sealed record whose public members are exactly the eight settings of a commit, the derived flag that says whether the line can change the device, and what a record adds by itself.
	/// </summary>
	[Fact]
	public void CommitPlan_PublicMembers_AreExactlyTheSettingsOfACommit()
	{
		// Act
		string[] members = PublicMemberNames(typeof(CommitPlan));

		// Assert
		Assert.Equal(
			[".ctor", "<Clone>$", "EmptyReplyIsSuccess", "Equals", "Equals", "GetHashCode", "HasEffect", "LeavesMode", "Line", "ProbePromptFirst", "Questions", "SuccessPatterns", "Timeout", "ToString", "Variant"],
			members);
		Assert.True(typeof(CommitPlan).IsSealed);
		Assert.False(typeof(CommitPlan).IsAbstract);
	}

	/// <summary>
	/// Verifies the shape of the rejection record: a sealed record whose public members are exactly the five values of its constructor, the three it adds, and what a record adds by itself.
	/// </summary>
	[Fact]
	public void RejectedSend_PublicMembers_AreExactlyWhatTheRejectionTells()
	{
		// Act
		string[] members = PublicMemberNames(typeof(RejectedSend));

		// Assert
		Assert.Equal(
			[".ctor", "<Clone>$", "Cleanup", "Commands", "CommitLineSent", "Deconstruct", "DiscardConfirmed", "DiscardFailed", "Equals", "Equals", "GetHashCode", "Index", "RejectedLineWritten", "StartPrompt", "ToString"],
			members);
		Assert.True(typeof(RejectedSend).IsSealed);
		Assert.False(typeof(RejectedSend).IsAbstract);
	}

	/// <summary>
	/// Verifies that the two enumerations of the surface hold exactly the confirmed names with the confirmed values: a number that moves or a name that is added changes what a driver compiled against them means.
	/// </summary>
	[Fact]
	public void SpiEnumerations_HoldExactlyTheConfirmedNamesAndValues()
	{
		// Assert
		Assert.Equal(["Plain=0", "Confirmed=1", "Check=2"], ValuesOf<CommitVariant>());
		Assert.Equal(["NotAttempted=0", "Left=1", "Failed=2"], ValuesOf<RejectionCleanup>());
		Assert.Equal(typeof(int), Enum.GetUnderlyingType(typeof(CommitVariant)));
		Assert.Equal(typeof(int), Enum.GetUnderlyingType(typeof(RejectionCleanup)));
	}

	/// <summary>
	/// Verifies the access and the shape of each member of the driver base class that the surface opens: the session-run wrappers and the flows of the facade as protected static members, the commit plan runner as a protected
	/// member, and the two hooks as protected internal virtual members.
	/// </summary>
	/// <param name="name">The name of the member.</param>
	/// <param name="isStatic">Whether the member is static.</param>
	/// <param name="access">The access, as it is written in the source.</param>
	[Theory]
	[InlineData("CommitPlanAsync", false, "protected")]
	[InlineData("CommitWithAsync", true, "protected")]
	[InlineData("RunDriverAsync", true, "protected")]
	[InlineData("RequireComplete", true, "protected")]
	[InlineData("PlanOf", true, "protected")]
	[InlineData("ReadBudget", true, "protected")]
	[InlineData("RunSetupAsync", true, "protected")]
	[InlineData("RunStepsAsync", true, "protected")]
	[InlineData("QuestionMap", true, "protected")]
	[InlineData("EchoOf", true, "protected")]
	[InlineData("EnterEnableAsync", true, "protected")]
	[InlineData("IsPrivileged", true, "protected")]
	[InlineData("SendLineAsync", true, "protected")]
	[InlineData("RetainedLineCountAfterRejection", false, "protected internal")]
	[InlineData("SaveWithAnswerAsync", false, "protected internal")]
	public void DeviceDriver_OpenedMember_HasTheConfirmedAccess(string name, bool isStatic, string access)
	{
		// Act
		MethodInfo method = Method(typeof(DeviceDriver), name, isStatic);

		// Assert
		Assert.Equal(access, AccessOf(method));
	}

	/// <summary>
	/// Verifies that the commit plan runner cannot be overridden: a driver builds the plan and runs it, and the engine decides how a plan is sent, read and judged.
	/// </summary>
	[Fact]
	public void DeviceDriver_CommitPlanAsync_IsNotOverridable()
	{
		// Act
		MethodInfo method = Method(typeof(DeviceDriver), "CommitPlanAsync", isStatic: false);

		// Assert
		Assert.False(method.IsVirtual);
	}

	/// <summary>
	/// Verifies that the protected static members of the driver base class are exactly the twelve the surface opens, whatever their kind: no other flow of the engine, no field and no property is reachable from a driver by accident.
	/// </summary>
	[Fact]
	public void DeviceDriver_ProtectedStaticMembers_AreExactlyTheWrappersAndTheFacade()
	{
		// Act
		string[] names = NamesWithAccess(typeof(DeviceDriver), "protected", isStatic: true);

		// Assert
		Assert.Equal(
			["CommitWithAsync", "EchoOf", "EnterEnableAsync", "IsPrivileged", "PlanOf", "QuestionMap", "ReadBudget", "RequireComplete", "RunDriverAsync", "RunSetupAsync", "RunStepsAsync", "SendLineAsync"],
			names);
	}

	/// <summary>
	/// Verifies that the protected instance members of the driver base class are exactly the constructor, the descriptor, the failure message of the privileged mode and the plan runner: a driver is given nothing else of its own state.
	/// </summary>
	[Fact]
	public void DeviceDriver_ProtectedInstanceMembers_AreExactlyTheConstructorTheDescriptorTheMessageAndThePlanRunner()
	{
		// Act
		string[] names = NamesWithAccess(typeof(DeviceDriver), "protected", isStatic: false);

		// Assert
		Assert.Equal([".ctor", "CommitPlanAsync", "Descriptor", "EnableFailureMessage"], names);
	}

	/// <summary>
	/// Verifies that the protected internal members of the driver base class are exactly the seventeen hooks, none of them static.
	/// </summary>
	[Fact]
	public void DeviceDriver_ProtectedInternalMembers_AreExactlyTheHooks()
	{
		// Act
		string[] instance = NamesWithAccess(typeof(DeviceDriver), "protected internal", isStatic: false);
		string[] statics = NamesWithAccess(typeof(DeviceDriver), "protected internal", isStatic: true);

		// Assert
		Assert.Equal(
			[
				"CleanupAsync", "CommitAsync", "DialogLoginAsync", "DiscardAsync", "EnterCommandScopeAsync", "EnterConfigAsync", "EnterEnableAsync", "ExitConfigAsync", "ExitEnableAsync", "IsCandidateCleanAsync", "LeaveCommandScopeAsync", "LeaveConfigAfterFailureAsync", "LoginAsync",
				"PrepareAsync", "RetainedLineCountAfterRejection", "SaveAsync", "SaveWithAnswerAsync",
			],
			instance);
		Assert.Empty(statics);
	}

	/// <summary>
	/// Verifies that the driver base class has no member of the access that only its own assembly and its heirs share: the surface is the protected and the protected internal members and nothing between.
	/// </summary>
	[Fact]
	public void DeviceDriver_HasNoPrivateProtectedMember()
	{
		// Act
		string[] names = [.. NamesWithAccess(typeof(DeviceDriver), "private protected", isStatic: false), .. NamesWithAccess(typeof(DeviceDriver), "private protected", isStatic: true)];

		// Assert
		Assert.Empty(names);
	}

	/// <summary>
	/// Verifies the signature of each protected static member, parameter by parameter: the cancellation token comes last and has a default wherever there is one, and no flow takes it before an optional flag.
	/// </summary>
	[Fact]
	public void DeviceDriver_ProtectedStaticMembers_HaveTheConfirmedSignatures()
	{
		// Act
		string[] signatures = SignaturesOf("protected", isStatic: true);

		// Assert
		string[] expected =
			[
				"Dictionary<ReadPattern, T> QuestionMap<T>(IEnumerable<T> questions, Func<T, ValueTuple<string, RegexOptions>> patternOf, TimeSpan? settle = default)",
				"DriverRead EchoOf(string line, TimeSpan? timeout = default)",
				"Task<string> CommitWithAsync(DeviceSession session, Func<DriverContext, CancellationToken, ValueTask<string>> commit, string comment, CommitDetail detail, CancellationToken cancellationToken = default)",
				"Task<T> RunDriverAsync<T>(DeviceSession session, Func<DriverContext, CancellationToken, ValueTask<T>> operation, CancellationToken cancellationToken = default)",
				"TimeSpan ReadBudget(TimeSpan timeout)",
				"ValueTask RunSetupAsync(DriverContext context, CancellationToken cancellationToken = default)",
				"ValueTask RunStepsAsync(DriverContext context, IReadOnlyList<SetupStep> steps, CancellationToken cancellationToken = default)",
				"ValueTask<string> EnterEnableAsync(DriverContext context, string command, string failureMessage, bool probeAfter, CancellationToken cancellationToken = default)",
				"ValueTask<string> SendLineAsync(DriverContext context, string line, IReadOnlyList<ReadPattern> stops, TimeSpan? timeout, bool forceEcho = false, CancellationToken cancellationToken = default)",
				"bool IsPrivileged(PlatformMode mode)",
				"CommitPlan PlanOf(CommitSpec spec, string line, CommitVariant variant, TimeSpan timeout, IReadOnlyList<string> successPatterns, bool emptyReplyIsSuccess, IReadOnlyList<CommitQuestion> questions)",
				"void RequireComplete(DriverContext context, DriverReadResult result)",
			];
		Assert.Equal(expected.Order(StringComparer.Ordinal), signatures);
	}

	/// <summary>
	/// Verifies that the hooks that a driver in another assembly overrides keep the shape the engine calls them with: the count of retained lines takes the record of the rejection and returns the number or nothing, the save takes
	/// the answer of the caller, and both can be overridden.
	/// </summary>
	[Fact]
	public void DeviceDriver_OpenedHooks_AreVirtualWithTheConfirmedSignatures()
	{
		// Act
		MethodInfo retained = Method(typeof(DeviceDriver), "RetainedLineCountAfterRejection", isStatic: false);
		MethodInfo save = Method(typeof(DeviceDriver), "SaveWithAnswerAsync", isStatic: false);
		MethodInfo plan = Method(typeof(DeviceDriver), "CommitPlanAsync", isStatic: false);

		// Assert
		Assert.True(retained.IsVirtual && !retained.IsFinal);
		Assert.True(save.IsVirtual && !save.IsFinal);
		Assert.Equal("int? RetainedLineCountAfterRejection(RejectedSend rejected)", SignatureOf(retained));
		Assert.Equal("ValueTask<string> SaveWithAnswerAsync(DriverContext context, string command, bool? confirm, string confirmResponse, CancellationToken cancellationToken)", SignatureOf(save));
		Assert.Equal("ValueTask<string> CommitPlanAsync(DriverContext context, CommitPlan plan, CancellationToken cancellationToken)", SignatureOf(plan));
	}

	/// <summary>
	/// Verifies the return types of the two wrappers whose type a driver relies on: the commit wrapper returns the output of the commit and the line flow returns the text that arrived, never the internal reply record.
	/// </summary>
	[Fact]
	public void DeviceDriver_Wrappers_ReturnTheOutputAndTheText()
	{
		// Act
		MethodInfo commit = Method(typeof(DeviceDriver), "CommitWithAsync", isStatic: true);
		MethodInfo line = Method(typeof(DeviceDriver), "SendLineAsync", isStatic: true);

		// Assert
		Assert.Equal(typeof(Task<string>), commit.ReturnType);
		Assert.Equal(typeof(DeviceSession), commit.GetParameters()[0].ParameterType);
		Assert.Equal(typeof(ValueTask<string>), line.ReturnType);
	}

	/// <summary>
	/// Verifies that the run wrapper takes the session first and returns the task of the operation, and that it is the generic one.
	/// </summary>
	[Fact]
	public void DeviceDriver_RunDriverAsync_IsGenericOverTheResultOfTheOperation()
	{
		// Act
		MethodInfo run = Method(typeof(DeviceDriver), "RunDriverAsync", isStatic: true);

		// Assert
		Assert.True(run.IsGenericMethodDefinition);
		Assert.Equal(typeof(DeviceSession), run.GetParameters()[0].ParameterType);
		Assert.Equal(typeof(Task<>), run.ReturnType.GetGenericTypeDefinition());
	}

	/// <summary>
	/// Verifies that the session members the wrappers call are not public, and that no public member of the session runs a driver operation: the wrapper that does not ask the write gate stays on the driver base class.
	/// </summary>
	[Fact]
	public void DeviceSession_PublicMembers_DoNotRunADriverOperation()
	{
		// Act
		string[] names = [.. typeof(DeviceSession).GetMethods(BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public).Select(static method => method.Name)];

		// Assert
		Assert.DoesNotContain("RunDriverAsync", names);
		Assert.DoesNotContain("CommitWithAsync", names);
		Assert.All(["RunDriverAsync", "CommitWithAsync"], name => Assert.False(Assert.Single(typeof(DeviceSession).GetMethods(BindingFlags.Instance | BindingFlags.NonPublic), method => method.Name == name).IsPublic));
	}

	/// <summary>
	/// Verifies that the three promotions are public: the privileged query of the session, the comment check of the commit part of a description, and the shell-state read of the driver context.
	/// </summary>
	[Fact]
	public void PromotedMembers_ArePublic()
	{
		// Act
		MethodInfo enabled = Assert.Single(typeof(DeviceSession).GetMethods(DECLARED), static method => method.Name == "IsEnabledAsync");
		MethodInfo comment = Assert.Single(typeof(CommitSpec).GetMethods(DECLARED), static method => method.Name == "CommentProblem");
		MethodInfo shell = Assert.Single(typeof(DriverContext).GetProperties(DECLARED), static property => property.Name == "ShellStateKnown").GetMethod!;

		// Assert
		Assert.Equal("public", AccessOf(enabled));
		Assert.Equal("public", AccessOf(comment));
		Assert.Equal("public", AccessOf(shell));
	}

	/// <summary>
	/// Verifies the two detection priorities that every platform ranks its signatures by, beside the bounds of the range: the constants are public and their values are written out.
	/// </summary>
	[Fact]
	public void DetectionSignature_PriorityConstants_AreThePublicRanks()
	{
		// Act
		FieldInfo[] constants = [.. typeof(DetectionSignature).GetFields(BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly).Where(static field => field.IsLiteral)];
		Dictionary<string, object?> values = constants.ToDictionary(static field => field.Name, static field => field.GetRawConstantValue());

		// Assert
		Assert.Equal(["MAX_PRIORITY", "MIN_PRIORITY", "SHARED_PRIORITY", "SPECIFIC_PRIORITY"], [.. values.Keys.Order(StringComparer.Ordinal)]);
		Assert.Equal(90, values["SPECIFIC_PRIORITY"]);
		Assert.Equal(75, values["SHARED_PRIORITY"]);
	}
}
