// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Core.Engine;

namespace GoldBull.NetTiller.Core.Guards;

/// <summary>
/// Guards the write paths of a session: every public method of <see cref="DeviceSession"/>, every internal method of it that returns a task, and every method of <see cref="SessionContext"/> that returns a task, is
/// classified here by what it does to the device, so a new member cannot be added without deciding whether it writes and whose text it writes.
/// </summary>
/// <remarks>
/// <para>
/// The lists are keyed by the name of the method and the types of its parameters, so a new overload of a classified method is reported until it is classified too. A list that names a method that no longer exists is
/// reported as well, so the lists cannot go stale. The checks are made by pure functions that the tests also run against a fixture type with a member nobody classified, which shows that a new member fails.
/// </para>
/// <para>
/// <see cref="SessionMembers"/> is what a test of the session reads to learn which members hand the text of a caller to the device.
/// </para>
/// <para>
/// <see cref="InternalMembers"/> lists the internal entries. The operations that a driver or the client built write through the driver surface, so the origin of what they write is always the engine's, but four of
/// them (the driver-built operation, the driver-built commit, the save and the command of a file transfer) can place on a line a text that a caller chose: the comment or label of a commit, the save command, the answer to a
/// confirmation, the remote path that a transfer puts in its commands (the request of an upload is judged by the client where it enters, as a write of its own kind). Those are
/// classed <see cref="InternalMemberClass.CarriesOptionText"/>, so that whatever judges the text of a caller treats them as caller-text entries at the point where the option enters, and does not take their engine origin as proof
/// that no text of a caller is on the line. The configuration read behind <see cref="DeviceSession.GetConfigAsync(ConfigSource, ConfigRetrievalOptions, CancellationToken)"/> is classed the same way: it writes the retrieval command that a caller named, with the origin of the caller, and asks the write gate for it.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DeviceSessionWriteClassificationGuardTests
{
	/// <summary>How a public member of <see cref="DeviceSession"/> relates to the text that reaches the device.</summary>
	internal enum SessionMemberClass
	{
		/// <summary>The member hands text of the caller to the device: a command, a configuration line, raw text, the commit comment, or the configuration-mode command the caller names. Whatever judges the text of a caller has to cover it.</summary>
		Gated,

		/// <summary>The member writes nothing to the device: it reads, formats, or marks the state of the session.</summary>
		ReadOnly,

		/// <summary>The member writes engine text only, and none that the caller chose: it opens or closes the session, leaves a mode, or asks which mode the session is in.</summary>
		Lifecycle,
	}

	/// <summary>How a method of <see cref="SessionContext"/> that returns a task relates to the text that reaches the device.</summary>
	internal enum ContextMemberClass
	{
		/// <summary>The method writes no text; it reads.</summary>
		ReadOnly,

		/// <summary>The method writes engine text and says so: the driver surface of the context, the Enter that finds a prompt, a typed secret.</summary>
		EngineText,

		/// <summary>The method writes the text it is given with the origin that its caller names.</summary>
		OriginGiven,
	}

	/// <summary>How an internal method of <see cref="DeviceSession"/> that returns a task relates to the text that reaches the device.</summary>
	internal enum InternalMemberClass
	{
		/// <summary>The method writes nothing: it reads what the device sent.</summary>
		ReadOnly,

		/// <summary>The method writes engine text only: the Enter that finds a prompt, the lines that change a mode, or the probes of detection.</summary>
		EngineText,

		/// <summary>The method runs an operation that a driver or the client built, which writes with the engine origin, but the line it writes can hold a text that a caller chose in an option (a commit comment or label, a save command, the answer to a confirmation, the remote path of a file transfer).</summary>
		CarriesOptionText,
	}

	private const BindingFlags SESSION_MEMBERS = BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;

	private const BindingFlags CONTEXT_MEMBERS = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.DeclaredOnly;

	/// <summary>
	/// Gets the classification of every public method of <see cref="DeviceSession"/>, keyed by <see cref="SignatureOf"/>.
	/// </summary>
	/// <value>
	/// The entries classified <see cref="SessionMemberClass.Gated"/> are the members that take text from a caller and write it. A retrieval whose command is the default one writes engine text, and the one whose command the caller
	/// names writes the caller's, so both overloads are gated. The member that enters configuration mode takes the command of the caller and has the driver write it, so it is gated at its entry.
	/// </value>
	internal static IReadOnlyDictionary<string, SessionMemberClass> SessionMembers { get; } = new Dictionary<string, SessionMemberClass>(StringComparer.Ordinal)
	{
		["WriteAsync(String, CancellationToken)"] = SessionMemberClass.Gated,
		["SendCommandAsync(String, CommandOptions, CancellationToken)"] = SessionMemberClass.Gated,
		["SendConfigAsync(IEnumerable<String>, ConfigOptions, CancellationToken)"] = SessionMemberClass.Gated,
		["EnterConfigModeAsync(String, CancellationToken)"] = SessionMemberClass.Gated,
		["GetConfigAsync(ConfigSource, CancellationToken)"] = SessionMemberClass.Gated,
		["GetConfigAsync(ConfigSource, ConfigRetrievalOptions, CancellationToken)"] = SessionMemberClass.Gated,
		["CommitAsync(String, CancellationToken)"] = SessionMemberClass.Gated,
		["CommitAsync(String, TimeSpan?, CancellationToken)"] = SessionMemberClass.Gated,
		["CommitAsync(CommitRequest, CancellationToken)"] = SessionMemberClass.Gated,
		["ReadAsync(CancellationToken)"] = SessionMemberClass.ReadOnly,
		["AsTypedLine(String)"] = SessionMemberClass.ReadOnly,
		["StripPrompt(String)"] = SessionMemberClass.ReadOnly,
		["NoteOperationFailure(Exception)"] = SessionMemberClass.ReadOnly,
		["ExitConfigModeAsync(CancellationToken)"] = SessionMemberClass.Lifecycle,
		["IsEnabledAsync(CancellationToken)"] = SessionMemberClass.Lifecycle,
		["CreateAsync(IDeviceTransport, DeviceConnectionOptions, CancellationToken)"] = SessionMemberClass.Lifecycle,
		["DisposeAsync()"] = SessionMemberClass.Lifecycle,
	};

	/// <summary>
	/// Gets the classification of every method of <see cref="SessionContext"/> that returns a task (the only kind that can write to the transport), keyed by <see cref="SignatureOf"/>.
	/// </summary>
	/// <value>The classification of the public and internal methods that return a <see cref="Task"/> or a <see cref="ValueTask"/>.</value>
	internal static IReadOnlyDictionary<string, ContextMemberClass> ContextMembers { get; } = new Dictionary<string, ContextMemberClass>(StringComparer.Ordinal)
	{
		["WriteRawAsync(String, WriteOrigin, CancellationToken)"] = ContextMemberClass.OriginGiven,
		["WriteLineAsync(String, CancellationToken)"] = ContextMemberClass.EngineText,
		["WriteAsync(String, CancellationToken)"] = ContextMemberClass.EngineText,
		["WriteSecretAsync(DriverSecret, CancellationToken)"] = ContextMemberClass.EngineText,
		["WriteSecretAsync(DriverSecret, String, CancellationToken)"] = ContextMemberClass.EngineText,
		["ProbePromptAsync(CancellationToken)"] = ContextMemberClass.EngineText,
		["RebasePromptAsync(CancellationToken)"] = ContextMemberClass.EngineText,
		["FindPromptAsync(Boolean, Boolean, CancellationToken)"] = ContextMemberClass.EngineText,
		["ReadAsync(ReadSpec, CancellationToken)"] = ContextMemberClass.ReadOnly,
		["ReadUntilAsync(DriverRead, CancellationToken)"] = ContextMemberClass.ReadOnly,
	};

	/// <summary>
	/// Gets the classification of every internal method of <see cref="DeviceSession"/> that returns a task, keyed by <see cref="SignatureOf"/>.
	/// </summary>
	/// <value>The entries classified <see cref="InternalMemberClass.CarriesOptionText"/> are the ones that must be treated as caller-text entries at the point where the option of a caller enters the session.</value>
	internal static IReadOnlyDictionary<string, InternalMemberClass> InternalMembers { get; } = new Dictionary<string, InternalMemberClass>(StringComparer.Ordinal)
	{
		["RunDriverAsync(Func<DriverContext, CancellationToken, ValueTask<T>>, CancellationToken)"] = InternalMemberClass.CarriesOptionText,
		["CommitWithAsync(Func<DriverContext, CancellationToken, ValueTask<String>>, String, CommitDetail, CancellationToken)"] = InternalMemberClass.CarriesOptionText,
		["SaveConfigAsync(String, Boolean?, String, CancellationToken)"] = InternalMemberClass.CarriesOptionText,
		["SendEngineCommandAsync(String, CommandOptions, CancellationToken)"] = InternalMemberClass.CarriesOptionText,
		["ReadConfigAsync(ConfigSource, ConfigRetrievalOptions, CancellationToken)"] = InternalMemberClass.CarriesOptionText,
		["RunProbesAsync(Func<ProbeChannel, CancellationToken, ValueTask<T>>, CancellationToken)"] = InternalMemberClass.EngineText,
		["EnableAsync(CancellationToken)"] = InternalMemberClass.EngineText,
		["ExitEnableModeAsync(CancellationToken)"] = InternalMemberClass.EngineText,
		["FindPromptAsync(CancellationToken)"] = InternalMemberClass.EngineText,
		["IsInConfigModeAsync(CancellationToken)"] = InternalMemberClass.EngineText,
		["IsResponsiveAsync(TimeSpan, CancellationToken)"] = InternalMemberClass.EngineText,
		["ReadCommandEchoAsync(String, TimeSpan, Int32, CancellationToken)"] = InternalMemberClass.ReadOnly,
	};

	/// <summary>A type that stands for a session which gained members nobody classified: a new overload of a classified name, and a method of a new name.</summary>
	private interface IGrownSession
	{
		/// <summary>A classified method.</summary>
		/// <param name="data">The text.</param>
		/// <param name="cancellationToken">A token.</param>
		/// <returns>A task.</returns>
		Task WriteAsync(string data, CancellationToken cancellationToken);

		/// <summary>A new overload of a classified name.</summary>
		/// <param name="data">The bytes.</param>
		/// <param name="cancellationToken">A token.</param>
		/// <returns>A task.</returns>
		Task WriteAsync(byte[] data, CancellationToken cancellationToken);

		/// <summary>A method of a new name.</summary>
		/// <param name="text">The text.</param>
		/// <param name="cancellationToken">A token.</param>
		/// <returns>A task.</returns>
		Task SendRawAsync(string text, CancellationToken cancellationToken);
	}

	/// <summary>Gets the key of a method: its name and the types of its parameters, so overloads are told apart.</summary>
	/// <param name="method">The method.</param>
	/// <returns>The key, for example <c>CommitAsync(String, TimeSpan?, CancellationToken)</c>.</returns>
	internal static string SignatureOf(MethodInfo method)
	{
		ArgumentNullException.ThrowIfNull(method);

		return $"{method.Name}({string.Join(", ", method.GetParameters().Select(static parameter => NameOf(parameter.ParameterType)))})";
	}

	/// <summary>Gets the public methods of a type, without the accessors of properties and events.</summary>
	/// <param name="type">The type.</param>
	/// <returns>The methods that the type itself declares, static ones included.</returns>
	internal static IReadOnlyList<MethodInfo> PublicMethodsOf(Type type)
	{
		ArgumentNullException.ThrowIfNull(type);

		return [.. type.GetMethods(SESSION_MEMBERS).Where(static method => !method.IsSpecialName)];
	}

	/// <summary>Gets the methods of a type that can write to the transport: those that return a task and are not private.</summary>
	/// <param name="type">The type.</param>
	/// <returns>The public and internal methods that return a <see cref="Task"/> or a <see cref="ValueTask"/> of any result.</returns>
	internal static IReadOnlyList<MethodInfo> TaskMethodsOf(Type type)
	{
		ArgumentNullException.ThrowIfNull(type);

		return [.. type.GetMethods(CONTEXT_MEMBERS).Where(static method => !method.IsPrivate && !method.IsSpecialName && ReturnsTask(method.ReturnType))];
	}

	/// <summary>Gets the methods of a type that can write to the transport and are not public: those that return a task and are internal or protected.</summary>
	/// <param name="type">The type.</param>
	/// <returns>The internal methods that return a <see cref="Task"/> or a <see cref="ValueTask"/> of any result.</returns>
	internal static IReadOnlyList<MethodInfo> InternalTaskMethodsOf(Type type)
	{
		ArgumentNullException.ThrowIfNull(type);

		return [.. TaskMethodsOf(type).Where(static method => !method.IsPublic)];
	}

	/// <summary>Finds the methods that a classification does not name.</summary>
	/// <typeparam name="TClass">The type of the classification.</typeparam>
	/// <param name="methods">The methods of the type.</param>
	/// <param name="classification">The classification, keyed by <see cref="SignatureOf"/>.</param>
	/// <returns>The keys of the methods nobody classified, in order.</returns>
	internal static IReadOnlyList<string> Unclassified<TClass>(IEnumerable<MethodInfo> methods, IReadOnlyDictionary<string, TClass> classification)
	{
		ArgumentNullException.ThrowIfNull(methods);
		ArgumentNullException.ThrowIfNull(classification);

		return [.. methods.Select(SignatureOf).Where(signature => !classification.ContainsKey(signature)).Order(StringComparer.Ordinal)];
	}

	/// <summary>Finds the entries of a classification that name no method.</summary>
	/// <typeparam name="TClass">The type of the classification.</typeparam>
	/// <param name="methods">The methods of the type.</param>
	/// <param name="classification">The classification, keyed by <see cref="SignatureOf"/>.</param>
	/// <returns>The keys of the entries without a method, in order.</returns>
	internal static IReadOnlyList<string> Stale<TClass>(IEnumerable<MethodInfo> methods, IReadOnlyDictionary<string, TClass> classification)
	{
		ArgumentNullException.ThrowIfNull(methods);
		ArgumentNullException.ThrowIfNull(classification);

		HashSet<string> present = [.. methods.Select(SignatureOf)];
		return [.. classification.Keys.Where(key => !present.Contains(key)).Order(StringComparer.Ordinal)];
	}

	private static bool ReturnsTask(Type type) =>
		type == typeof(Task) || type == typeof(ValueTask) || (type.IsGenericType && type.GetGenericTypeDefinition() is { } definition && (definition == typeof(Task<>) || definition == typeof(ValueTask<>)));

	private static string NameOf(Type type)
	{
		if (Nullable.GetUnderlyingType(type) is { } underlying)
		{
			return NameOf(underlying) + "?";
		}

		if (type.IsGenericType)
		{
			return type.Name[..type.Name.IndexOf('`', StringComparison.Ordinal)] + "<" + string.Join(", ", type.GetGenericArguments().Select(NameOf)) + ">";
		}

		return type.IsArray ? NameOf(type.GetElementType()!) + "[]" : type.Name;
	}

	/// <summary>
	/// Verifies that every public method of the session is classified, so a new write path is decided before it exists. Fails with the key of each method that nobody classified.
	/// </summary>
	[Fact]
	public void EveryPublicMethodOfDeviceSession_IsClassified()
	{
		// Arrange
		IReadOnlyList<MethodInfo> methods = PublicMethodsOf(typeof(DeviceSession));

		// Act
		IReadOnlyList<string> unclassified = Unclassified(methods, SessionMembers);

		// Assert
		Assert.NotEmpty(methods);
		Assert.Empty(unclassified);
	}

	/// <summary>
	/// Verifies that the classification of the session names only methods that exist, so a removed or renamed member does not leave a stale decision behind.
	/// </summary>
	[Fact]
	public void TheClassificationOfDeviceSession_NamesOnlyMethodsThatExist()
	{
		// Arrange
		IReadOnlyList<MethodInfo> methods = PublicMethodsOf(typeof(DeviceSession));

		// Act
		IReadOnlyList<string> stale = Stale(methods, SessionMembers);

		// Assert
		Assert.Empty(stale);
	}

	/// <summary>
	/// Verifies that the check fails for a session that gained a member: a method of a new name and a new overload of a classified name are both reported, and the classified one is not.
	/// </summary>
	[Fact]
	public void Unclassified_WithAGrownSession_ReportsTheNewMethodAndTheNewOverload()
	{
		// Arrange
		IReadOnlyList<MethodInfo> methods = PublicMethodsOf(typeof(IGrownSession));

		// Act
		IReadOnlyList<string> unclassified = Unclassified(methods, SessionMembers);

		// Assert
		Assert.Equal(["SendRawAsync(String, CancellationToken)", "WriteAsync(Byte[], CancellationToken)"], unclassified);
	}

	/// <summary>
	/// Verifies that the members which hand the text of a caller to the device are exactly the ones this guard lists, and that the lifecycle and read-only members are not among them.
	/// </summary>
	[Fact]
	public void TheGatedMembers_AreTheOnesThatHandCallerTextToTheDevice()
	{
		// Arrange and Act
		string[] gated = [.. SessionMembers.Where(static entry => entry.Value == SessionMemberClass.Gated).Select(static entry => entry.Key).Order(StringComparer.Ordinal)];

		// Assert
		Assert.Equal(
			[
				"CommitAsync(CommitRequest, CancellationToken)",
				"CommitAsync(String, CancellationToken)",
				"CommitAsync(String, TimeSpan?, CancellationToken)",
				"EnterConfigModeAsync(String, CancellationToken)",
				"GetConfigAsync(ConfigSource, CancellationToken)",
				"GetConfigAsync(ConfigSource, ConfigRetrievalOptions, CancellationToken)",
				"SendCommandAsync(String, CommandOptions, CancellationToken)",
				"SendConfigAsync(IEnumerable<String>, ConfigOptions, CancellationToken)",
				"WriteAsync(String, CancellationToken)",
			],
			gated);
	}

	/// <summary>
	/// Verifies that every method of the context that returns a task is classified: the only methods that can write to the transport are the ones that return a task, so a new write path of the context is decided
	/// before it exists. Fails with the key of each method that nobody classified.
	/// </summary>
	[Fact]
	public void EveryTaskMethodOfSessionContext_IsClassified()
	{
		// Arrange
		IReadOnlyList<MethodInfo> methods = TaskMethodsOf(typeof(SessionContext));

		// Act
		IReadOnlyList<string> unclassified = Unclassified(methods, ContextMembers);

		// Assert
		Assert.NotEmpty(methods);
		Assert.Empty(unclassified);
	}

	/// <summary>
	/// Verifies that the classification of the context names only methods that exist.
	/// </summary>
	[Fact]
	public void TheClassificationOfSessionContext_NamesOnlyMethodsThatExist()
	{
		// Arrange
		IReadOnlyList<MethodInfo> methods = TaskMethodsOf(typeof(SessionContext));

		// Act
		IReadOnlyList<string> stale = Stale(methods, ContextMembers);

		// Assert
		Assert.Empty(stale);
	}

	/// <summary>
	/// Verifies that the check fails for a context that gained a method which returns a task and that nobody classified.
	/// </summary>
	[Fact]
	public void Unclassified_WithAContextThatGainedATaskMethod_ReportsIt()
	{
		// Arrange
		IReadOnlyList<MethodInfo> methods = TaskMethodsOf(typeof(IGrownSession));

		// Act
		IReadOnlyList<string> unclassified = Unclassified(methods, ContextMembers);

		// Assert
		Assert.Equal(["SendRawAsync(String, CancellationToken)", "WriteAsync(Byte[], CancellationToken)"], unclassified);
	}


	/// <summary>
	/// Verifies that every internal method of the session that returns a task is classified, so an internal entry that runs a driver-built operation, or any other path that can write, is decided before it exists. Fails with
	/// the key of each method that nobody classified.
	/// </summary>
	[Fact]
	public void EveryInternalTaskMethodOfDeviceSession_IsClassified()
	{
		// Arrange
		IReadOnlyList<MethodInfo> methods = InternalTaskMethodsOf(typeof(DeviceSession));

		// Act
		IReadOnlyList<string> unclassified = Unclassified(methods, InternalMembers);

		// Assert
		Assert.NotEmpty(methods);
		Assert.Empty(unclassified);
	}

	/// <summary>
	/// Verifies that the classification of the internal methods names only methods that exist.
	/// </summary>
	[Fact]
	public void TheClassificationOfTheInternalMethods_NamesOnlyMethodsThatExist()
	{
		// Arrange
		IReadOnlyList<MethodInfo> methods = InternalTaskMethodsOf(typeof(DeviceSession));

		// Act
		IReadOnlyList<string> stale = Stale(methods, InternalMembers);

		// Assert
		Assert.Empty(stale);
	}

	/// <summary>
	/// Verifies that the internal entries which can carry text that a caller chose are exactly the driver-built operation, the driver-built commit, the save, the command of a file transfer and the configuration read, so a new entry of that kind is added here on purpose.
	/// </summary>
	[Fact]
	public void TheInternalMembersThatCarryOptionText_AreTheDriverBuiltOperations_TheSaveTheTransferCommandAndTheConfigRead()
	{
		// Arrange and Act
		string[] carriers = [.. InternalMembers.Where(static entry => entry.Value == InternalMemberClass.CarriesOptionText).Select(static entry => entry.Key).Order(StringComparer.Ordinal)];

		// Assert
		Assert.Equal(
			[
				"CommitWithAsync(Func<DriverContext, CancellationToken, ValueTask<String>>, String, CommitDetail, CancellationToken)",
				"ReadConfigAsync(ConfigSource, ConfigRetrievalOptions, CancellationToken)",
				"RunDriverAsync(Func<DriverContext, CancellationToken, ValueTask<T>>, CancellationToken)",
				"SaveConfigAsync(String, Boolean?, String, CancellationToken)",
				"SendEngineCommandAsync(String, CommandOptions, CancellationToken)",
			],
			carriers);
	}

	/// <summary>
	/// Verifies that the check fails for an internal task method that nobody classified.
	/// </summary>
	[Fact]
	public void Unclassified_WithInternalMethodsNobodyClassified_ReportsThem()
	{
		// Arrange
		IReadOnlyList<MethodInfo> methods = TaskMethodsOf(typeof(IGrownSession));

		// Act
		IReadOnlyList<string> unclassified = Unclassified(methods, InternalMembers);

		// Assert
		Assert.Equal(["SendRawAsync(String, CancellationToken)", "WriteAsync(Byte[], CancellationToken)", "WriteAsync(String, CancellationToken)"], unclassified);
	}
}
