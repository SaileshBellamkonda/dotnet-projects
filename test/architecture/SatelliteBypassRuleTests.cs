// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Architecture;

/// <summary>
/// Tests of the satellite bypass rule: the step and activity layers of a pack must not go around the facade of the engine layer they build on, and the probes prove that the rule fails on each bypass, stays quiet on the allowed
/// shapes, and treats comments, string literals and the code inside interpolation holes the way the comment on the rule says. The syntax checks (target-typed creation, <c>with</c>, failure message) do not scan a region that a
/// preprocessor directive disables, and no finding is raised for the directive itself.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public class SatelliteBypassRuleTests
{
	private const string PROBE_PATH = "samples/NetTiller.Probe.Workflow/Steps/ProbeSteps.cs";

	private const string TARGET_MEMBERS =
		"namespace Probe; public sealed class Requests { public DeviceTarget Target { get; init; } = default!; } "
		+ "public sealed class Runner { public DeviceTarget ResolveTarget(object connection) => default!; public Task<DeviceTarget> ResolveTargetAsync(object connection) => default!; public string SafeMessage(string? message) => message ?? string.Empty; }";

	/// <summary>
	/// Verifies that each construct that goes around the facade is reported once, under the name of its own check: a failure exception that the satellite creates itself (written plain, qualified, or with the target type taken
	/// from the declaration), a device target that it creates or copies with a <c>with</c> expression, and a failure whose message does not come from <c>SafeMessage</c>.
	/// </summary>
	/// <param name="statements">The statements of a method of a probe class.</param>
	/// <param name="rule">The name that the finding carries.</param>
	[Theory]
	[InlineData("throw new StepFailureException(\"x\");", "satellite-bypass new-step-failure")]
	[InlineData("throw new Workflow.StepFailureException(\"x\");", "satellite-bypass new-step-failure")]
	[InlineData("throw new global::GoldBull.Workflow.StepFailureException(\"x\", inner);", "satellite-bypass new-step-failure")]
	[InlineData("throw new StepFailureException\n\t(\"x\");", "satellite-bypass new-step-failure")]
	[InlineData("throw new DurableTaskFailureException(\"x\");", "satellite-bypass new-durable-task-failure")]
	[InlineData("DeviceTarget t = new DeviceTarget(\"h\", 22);", "satellite-bypass new-device-target")]
	[InlineData("DeviceTarget t = new DeviceTarget { };", "satellite-bypass new-device-target")]
	[InlineData("DeviceTarget? t = new global::GoldBull.NetTiller.Core.DeviceTarget(\"h\", 22);", "satellite-bypass new-device-target")]
	[InlineData("DeviceTarget t = new(\"h\", 22);", "satellite-bypass implicit-new")]
	[InlineData("DeviceTarget? t = new(\"h\", 22);", "satellite-bypass implicit-new")]
	[InlineData("StepFailureException e = new(\"x\");", "satellite-bypass implicit-new")]
	[InlineData("DurableTaskFailureException e = new(\"x\");", "satellite-bypass implicit-new")]
	[InlineData("DeviceTarget t; t = new(\"h\", 22);", "satellite-bypass implicit-new")]
	[InlineData("DeviceTarget a = Pick(); DeviceTarget b = a with { Host = \"other\" };", "satellite-bypass with-target")]
	[InlineData("DeviceTarget? a = Pick(); DeviceTarget? b = a! with { Host = \"other\" };", "satellite-bypass with-target")]
	[InlineData("DeviceTarget b = this.Held with { Host = \"other\" };", "satellite-bypass with-target")]
	[InlineData("DeviceTarget b = request.Target with { Host = \"other\" };", "satellite-bypass with-target")]
	[InlineData("DeviceTarget b = runner.ResolveTarget(connection) with { Host = \"other\" };", "satellite-bypass with-target")]
	[InlineData("var t = runner.ResolveTarget(connection); var u = t with { Host = \"other\" };", "satellite-bypass with-target")]
	[InlineData("var t = await runner.ResolveTargetAsync(connection); var u = t with { Host = \"other\" };", "satellite-bypass with-target")]
	[InlineData("var t = (runner.ResolveTarget(connection))!; var u = t with { Host = \"other\" };", "satellite-bypass with-target")]
	[InlineData("var t = request.Target; var u = t with { Host = \"other\" };", "satellite-bypass with-target")]
	[InlineData("DeviceTarget u = (await runner.ResolveTargetAsync(connection)) with { Host = \"other\" };", "satellite-bypass with-target")]
	[InlineData("DeviceTarget u = (DeviceTarget)other with { Host = \"other\" };", "satellite-bypass with-target")]
	[InlineData("DeviceTarget u = request?.Target with { Host = \"other\" };", "satellite-bypass with-target")]
	[InlineData("DeviceTarget u = request?.Held.Target with { Host = \"other\" };", "satellite-bypass with-target")]
	[InlineData("DeviceTarget u = targets[0] with { Host = \"other\" };", "satellite-bypass with-unknown")]
	[InlineData("DeviceTarget u = items?[0] with { Host = \"other\" };", "satellite-bypass with-unknown")]
	[InlineData("DeviceTarget u = (flag ? first : second) with { Host = \"other\" };", "satellite-bypass with-unknown")]
	[InlineData("var x = items[0]; var u = x with { Host = \"other\" };", "satellite-bypass with-unknown")]
	[InlineData("foreach (var item in items) { var u = item with { Host = \"other\" }; }", "satellite-bypass with-unknown")]
	[InlineData("var all = items.Select(item => item with { Host = \"other\" });", "satellite-bypass with-unknown")]
	[InlineData("if (o is var t) { var u = t with { Host = \"other\" }; }", "satellite-bypass with-unknown")]
	[InlineData("if (o is { Port: 22 } t) { var u = t with { Host = \"other\" }; }", "satellite-bypass with-unknown")]
	[InlineData("var (a, b) = Pair(); var u = b with { Host = \"other\" };", "satellite-bypass with-unknown")]
	[InlineData("var (a, (b, c)) = Triple(); var u = c with { Host = \"other\" };", "satellite-bypass with-unknown")]
	[InlineData("if (o is var (a, b)) { var u = a with { Host = \"other\" }; }", "satellite-bypass with-unknown")]
	[InlineData("foreach (var (a, b) in pairs) { var u = a with { Host = \"other\" }; }", "satellite-bypass with-unknown")]
	[InlineData("throw NetTillerFailure.Create(code, ex.Message);", "satellite-bypass failure-message")]
	[InlineData("throw NetTillerFailure.Create(code, \"fixed text\");", "satellite-bypass failure-message")]
	[InlineData("throw NetTillerFailure.Create(code, message);", "satellite-bypass failure-message")]
	[InlineData("throw NetTillerFailure.Create(code, null);", "satellite-bypass failure-message")]
	[InlineData("throw NetTillerFailure.Create(code, runner.SafeMessage(m) + ex.Message);", "satellite-bypass failure-message")]
	[InlineData("throw NetTillerFailure.Create(code, runner.SafeMessage(m) ?? ex.Message);", "satellite-bypass failure-message")]
	[InlineData("throw NetTillerFailure.Create(message: ex.Message, code: code);", "satellite-bypass failure-message")]
	[InlineData("throw GoldBull.Workflow.NetTillerFailure.Create(code, ex.Message, cause);", "satellite-bypass failure-message")]
	[InlineData("throw NetTillerFailure.Create(code, helper.Safe(ex.Message));", "satellite-bypass failure-message")]
	[InlineData("throw NetTillerFailure.Create(code, SafeMessage(\"text\"), cause);", "satellite-bypass failure-message")]
	[InlineData("throw NetTillerFailure.Create(code, SafeMessage(ex.Message));", "satellite-bypass failure-message")]
	public void Scan_OnABypassOfTheFacade_ReportsItUnderItsOwnCheck(string statements, string rule)
	{
		// Arrange
		FrozenSet<string> targets = TargetNamesWith("Held", "Target", "ResolveTarget");
		CSharpSourceFile file = Probe(InMethod(statements));

		// Act
		IReadOnlyList<SourceViolation> violations = SatelliteBypassRules.Scan(file, targets);

		// Assert
		SourceViolation violation = Assert.Single(violations);
		Assert.Equal(rule, violation.Rule);
		Assert.Equal(PROBE_PATH, violation.File);
	}

	/// <summary>
	/// Verifies that a target-typed creation is read where the declared type tells what it creates: a field, a property initializer, a returned value and an expression-bodied member, with the type taken through <c>Task</c> and
	/// <c>ValueTask</c> and through the nullable annotation.
	/// </summary>
	/// <param name="members">The members of a probe class.</param>
	[Theory]
	[InlineData("private DeviceTarget _target = new(\"h\", 22);")]
	[InlineData("public DeviceTarget Target { get; } = new(\"h\", 22);")]
	[InlineData("public DeviceTarget Make() { return new(\"h\", 22); }")]
	[InlineData("public DeviceTarget? Make() => new(\"h\", 22);")]
	[InlineData("public DeviceTarget Made => new(\"h\", 22);")]
	[InlineData("public StepFailureException Fail() => new(\"x\");")]
	[InlineData("public async Task<DeviceTarget> MakeAsync() { await Task.Yield(); return new(\"h\", 22); }")]
	[InlineData("public async ValueTask<DeviceTarget> MakeAsync() { await Task.Yield(); return new(\"h\", 22); }")]
	[InlineData("public void Run() { DeviceTarget Make() { return new(\"h\", 22); } _ = Make(); }")]
	[InlineData("public void Run() { DeviceTarget Make() => new(\"h\", 22); _ = Make(); }")]
	[InlineData("public void Run() { async Task<DeviceTarget> MakeAsync() { await Task.Yield(); return new(\"h\", 22); } _ = MakeAsync(); }")]
	[InlineData("public DeviceTarget Held { get { return new(\"h\", 22); } }")]
	[InlineData("public List<DeviceTarget> Many { get; } = [new(\"h\", 22)];")]
	public void Scan_OnATargetTypedCreationOfAProtectedType_ReportsIt(string members)
	{
		// Arrange
		CSharpSourceFile file = Probe(InClass(members));

		// Act
		IReadOnlyList<SourceViolation> violations = SatelliteBypassRules.Scan(file, FrozenSet<string>.Empty);

		// Assert
		SourceViolation violation = Assert.Single(violations);
		Assert.Equal("satellite-bypass implicit-new", violation.Rule);
	}

	/// <summary>
	/// Verifies that a target-typed creation of another type is left alone, also where the protected type is only a type argument or where the method is not asynchronous and so creates the task itself.
	/// </summary>
	/// <param name="members">The members of a probe class.</param>
	[Theory]
	[InlineData("public ValueTask<DeviceTarget> MakeAsync() => new(Pick());")]
	[InlineData("public Task<DeviceTarget> MakeAsync() => Task.FromResult(Pick());")]
	[InlineData("private DeviceStepRunOptions _options = new();")]
	[InlineData("public List<DeviceTarget> Many { get; } = new();")]
	[InlineData("public IReadOnlyList<DeviceTarget> Many() { return new List<DeviceTarget>(); }")]
	[InlineData("public void Run() { ValueTask<DeviceTarget> Make() => new(Pick()); _ = Make(); }")]
	[InlineData("public void Run() { Task<DeviceTarget> Make() => Task.FromResult(Pick()); _ = Make(); }")]
	public void Scan_OnATargetTypedCreationOfAnotherType_ReportsNothing(string members)
	{
		// Arrange
		CSharpSourceFile file = Probe(InClass(members));

		// Act
		IReadOnlyList<SourceViolation> violations = SatelliteBypassRules.Scan(file, FrozenSet<string>.Empty);

		// Assert
		Assert.Empty(violations);
	}

	/// <summary>
	/// Verifies that a target-typed creation is typed from the context that the syntax gives when no declaration of the file names the type: an assignment to a member that holds a device target anywhere in the product (also in an
	/// object initializer), a position through a parenthesis, either arm of a conditional or of a switch expression and the right side of <c>??</c>, and an element of a collection expression, an array initializer or a collection
	/// initializer whose declared type names the element.
	/// </summary>
	/// <param name="statements">The statements of a method of a probe class.</param>
	[Theory]
	[InlineData("Target = new(\"h\", 22);")]
	[InlineData("var request = new Requests { Target = new(\"h\", 22) };")]
	[InlineData("DeviceTarget t = flag ? new(\"h\", 22) : Pick();")]
	[InlineData("DeviceTarget t = flag ? Pick() : new(\"h\", 22);")]
	[InlineData("DeviceTarget t = Pick() ?? new(\"h\", 22);")]
	[InlineData("DeviceTarget t = (new(\"h\", 22));")]
	[InlineData("DeviceTarget t = flag ? (Pick() ?? new(\"h\", 22)) : Pick();")]
	[InlineData("DeviceTarget t = kind switch { 1 => new(\"h\", 22), _ => Pick() };")]
	[InlineData("DeviceTarget[] all = [new(\"h\", 22)];")]
	[InlineData("List<DeviceTarget> all = [new(\"h\", 22)];")]
	[InlineData("DeviceTarget[] all = { new(\"h\", 22) };")]
	[InlineData("DeviceTarget[] all = new DeviceTarget[] { new(\"h\", 22) };")]
	[InlineData("List<DeviceTarget> all = new List<DeviceTarget> { new(\"h\", 22) };")]
	[InlineData("List<DeviceTarget> all = new() { new(\"h\", 22) };")]
	[InlineData("IReadOnlyList<StepFailureException> all = [new(\"x\")];")]
	[InlineData("List<DeviceTarget>? all = [new(\"h\", 22)];")]
	[InlineData("System.Collections.Generic.List<DeviceTarget> all = [new(\"h\", 22)];")]
	public void Scan_OnATargetTypedCreationThatTheContextTypes_ReportsIt(string statements)
	{
		// Arrange
		CSharpSourceFile file = Probe(InMethod(statements));

		// Act
		IReadOnlyList<SourceViolation> violations = SatelliteBypassRules.Scan(file, TargetNamesWith("Target"));

		// Assert
		SourceViolation violation = Assert.Single(violations);
		Assert.Equal("satellite-bypass implicit-new", violation.Rule);
		Assert.Equal(7, violation.Line);
	}

	/// <summary>
	/// Verifies the choice for a target-typed creation whose context the syntax cannot type: when it has arguments (a device target cannot be created without its host, so a creation without arguments is some other type) it is
	/// reported as unreadable and not passed over, because the rule cannot tell what it creates, and the author writes the type. The contexts are an argument (positional or named), a lambda, an element that is not of a plain
	/// collection, a target that is no name, and an assignment to a name whose type is not known (a <c>var</c> local typed from something that the syntax does not type, a loop, pattern or lambda variable). A creation of the same kind in a context that types it (a declaration, an assignment to a name, a return, a conditional, a collection element) is judged by its type instead.
	/// </summary>
	/// <param name="members">The members of a probe class.</param>
	[Theory]
	[InlineData("public void Run() { Run(new(\"h\", 22)); }")]
	[InlineData("public void Run() { Run(target: new(\"h\", 22)); }")]
	[InlineData("public void Run() { Func<DeviceTarget> make = () => new(\"h\", 22); }")]
	[InlineData("public void Run() { Func<DeviceTarget> make = () => { return new(\"h\", 22); }; }")]
	[InlineData("public void Run() { map[\"a\"] = new(\"h\", 22); }")]
	[InlineData("public void Run() { Dictionary<string, DeviceTarget> map = new() { { \"a\", new(\"h\", 22) } }; }")]
	[InlineData("public void Run() { Dictionary<string, DeviceTarget> map = new() { [\"a\"] = new(\"h\", 22) }; }")]
	[InlineData("public void Run() { Run([new(\"h\", 22)]); }")]
	[InlineData("public void Run(IList<DeviceTarget> items) { var x = items[0]; x = new(\"h\", 22); }")]
	[InlineData("public void Run(IEnumerable<DeviceTarget> items) { foreach (var item in items) { item = new(\"h\", 22); } }")]
	[InlineData("public void Run(IEnumerable<DeviceTarget> items) { var all = items.Select(item => { item = new(\"h\", 22); return item; }); }")]
	[InlineData("public void Run(object o) { if (o is var t) { t = new(\"h\", 22); } }")]
	[InlineData("public DeviceTarget Run() { Func<Uri> make = () => { return new(\"http://x\"); }; return default!; }")]
	public void Scan_OnATargetTypedCreationThatTheSyntaxCannotType_ReportsItAsUnreadable(string members)
	{
		// Arrange
		CSharpSourceFile file = Probe(InClass(members));

		// Act
		IReadOnlyList<SourceViolation> violations = SatelliteBypassRules.Scan(file, FrozenSet<string>.Empty);

		// Assert
		SourceViolation violation = Assert.Single(violations);
		Assert.Equal("satellite-bypass implicit-new-unreadable", violation.Rule);
		Assert.Contains("write the type", violation.Detail, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a target-typed creation of another type is left alone in every position that the rule reads, and that a creation without arguments is left alone where the context cannot be typed: a member that is not a device
	/// target, an element of a collection of another type, an arm of a conditional or of <c>??</c>, a plain-typed target, and a lambda or an argument that gets no arguments of its own.
	/// </summary>
	/// <param name="statements">The statements of a method of a probe class.</param>
	[Theory]
	[InlineData("Options = new(1);")]
	[InlineData("Uri u = flag ? new(\"http://a\") : new(\"http://b\");")]
	[InlineData("Uri u = Pick() ?? new(\"http://a\");")]
	[InlineData("Uri u = (new(\"http://a\"));")]
	[InlineData("Uri u = kind switch { 1 => new(\"http://a\"), _ => Pick() };")]
	[InlineData("List<Uri> urls = [new(\"http://a\")];")]
	[InlineData("Uri[] urls = { new(\"http://a\") };")]
	[InlineData("Uri[] urls = new Uri[] { new(\"http://a\") };")]
	[InlineData("List<Uri> urls = new() { new(\"http://a\") };")]
	[InlineData("Run(new());")]
	[InlineData("Run(new() { ChangesDevice = false });")]
	[InlineData("Func<Uri> make = () => new();")]
	[InlineData("string s = new(chars);")]
	[InlineData("StepFailures all = [new(\"x\")];")]
	[InlineData("DeviceStepRunOptions Target = new(); Target = new(1);")]
	[InlineData("var options = new DeviceStepRunOptions(); options = new(1);")]
	[InlineData("var options = new DeviceStepRunOptions(); var sizes = items.Select(options => 1); options = new(1);")]
	[InlineData("object snapshot = Pick(); snapshot = new(\"x\");")]
	public void Scan_OnATargetTypedCreationOfAnotherType_ReportsNothingInAnyPosition(string statements)
	{
		// Arrange
		CSharpSourceFile file = Probe(InMethod(statements));

		// Act
		IReadOnlyList<SourceViolation> violations = SatelliteBypassRules.Scan(file, TargetNamesWith("Target"));

		// Assert
		Assert.Empty(violations);
	}

	/// <summary>
	/// Verifies that a <c>with</c> expression on a name that the file declares as a device target is reported by the declared type alone (the names of the product are not consulted), for each kind of declaration: a parameter, a
	/// property, a field, a method, a loop variable, a pattern variable, an out variable, and a <c>var</c> local typed from a method of the file.
	/// </summary>
	/// <param name="members">The members of a probe class.</param>
	[Theory]
	[InlineData("public void Run(DeviceTarget t) { DeviceTarget u = t with { Host = \"x\" }; }")]
	[InlineData("public DeviceTarget Held { get; } = default!; public void Run() { DeviceTarget u = Held with { Host = \"x\" }; }")]
	[InlineData("private DeviceTarget _held = default!; public void Run() { DeviceTarget u = _held with { Host = \"x\" }; }")]
	[InlineData("public DeviceTarget Pick() => default!; public void Run() { DeviceTarget u = Pick() with { Host = \"x\" }; }")]
	[InlineData("public void Run(IEnumerable<DeviceTarget> all) { foreach (DeviceTarget t in all) { DeviceTarget u = t with { Host = \"x\" }; } }")]
	[InlineData("public void Run(object o) { if (o is DeviceTarget t) { DeviceTarget u = t with { Host = \"x\" }; } }")]
	[InlineData("public void Run() { Resolve(out DeviceTarget t); DeviceTarget u = t with { Host = \"x\" }; }")]
	[InlineData("public DeviceTarget Pick() => default!; public void Run() { var t = Pick(); var u = t with { Host = \"x\" }; }")]
	[InlineData("public Task<DeviceTarget> PickAsync() => default!; public async Task Run() { var t = await PickAsync(); var u = t with { Host = \"x\" }; }")]
	[InlineData("public void Run(object o) { if (o is DeviceTarget { Port: 22 } t) { DeviceTarget u = t with { Host = \"x\" }; } }")]
	[InlineData("public DeviceTarget Run(object o) => o switch { DeviceTarget { Host: \"h\" } t => t with { Host = \"x\" }, _ => default! };")]
	public void Scan_OnAWithOnATargetThatTheFileDeclares_ReportsTheCopy(string members)
	{
		// Arrange
		CSharpSourceFile file = Probe(InClass(members));

		// Act
		IReadOnlyList<SourceViolation> violations = SatelliteBypassRules.Scan(file, FrozenSet<string>.Empty);

		// Assert
		SourceViolation violation = Assert.Single(violations);
		Assert.Equal("satellite-bypass with-target", violation.Rule);
	}

	/// <summary>
	/// Verifies the same declarations with another type: a <c>with</c> on a parameter, property, field, method, loop variable, pattern variable, out variable or <c>var</c> local that the file declares as another type is left alone.
	/// </summary>
	/// <param name="members">The members of a probe class.</param>
	[Theory]
	[InlineData("public void Run(DeviceStepRunOptions t) { DeviceStepRunOptions u = t with { ChangesDevice = true }; }")]
	[InlineData("public DeviceStepRunOptions Held { get; } = default!; public void Run() { DeviceStepRunOptions u = Held with { ChangesDevice = true }; }")]
	[InlineData("private DeviceStepRunOptions _held = default!; public void Run() { DeviceStepRunOptions u = _held with { ChangesDevice = true }; }")]
	[InlineData("public DeviceStepRunOptions Pick() => default!; public void Run() { DeviceStepRunOptions u = Pick() with { ChangesDevice = true }; }")]
	[InlineData("public void Run(IEnumerable<DeviceStepRunOptions> all) { foreach (DeviceStepRunOptions t in all) { DeviceStepRunOptions u = t with { ChangesDevice = true }; } }")]
	[InlineData("public void Run(object o) { if (o is DeviceStepRunOptions t) { DeviceStepRunOptions u = t with { ChangesDevice = true }; } }")]
	[InlineData("public void Run() { Resolve(out DeviceStepRunOptions t); DeviceStepRunOptions u = t with { ChangesDevice = true }; }")]
	[InlineData("public DeviceStepRunOptions Pick() => default!; public void Run() { var t = Pick(); var u = t with { ChangesDevice = true }; }")]
	[InlineData("public Task<DeviceStepRunOptions> PickAsync() => default!; public async Task Run() { var t = await PickAsync(); var u = t with { ChangesDevice = true }; }")]
	[InlineData("public void Run(object o) { if (o is DeviceStepRunOptions { ChangesDevice: true } t) { DeviceStepRunOptions u = t with { ChangesDevice = false }; } }")]
	public void Scan_OnAWithOnAnotherTypeThatTheFileDeclares_ReportsNothing(string members)
	{
		// Arrange
		CSharpSourceFile file = Probe(InClass(members));

		// Act
		IReadOnlyList<SourceViolation> violations = SatelliteBypassRules.Scan(file, FrozenSet<string>.Empty);

		// Assert
		Assert.Empty(violations);
	}

	/// <summary>
	/// Verifies the types that are found through a chain of locals: a <c>var</c> local typed from a call of the runner is a device target, so the copy of a copy is reported at each <c>with</c>; a <c>var</c> local created with
	/// <c>new DeviceTarget(</c> is reported at its creation and at its copy; and the finding for an operand whose type the syntax does not tell says so.
	/// </summary>
	[Fact]
	public void Scan_OnACopyOfACopyOfATarget_ReportsEachCopy()
	{
		// Arrange
		CSharpSourceFile chain = Probe(InMethod("var t = runner.ResolveTarget(connection);\nvar u = t with { Host = \"x\" };\nvar v = u with { Port = 1 };"));
		CSharpSourceFile created = Probe(InMethod("var t = new DeviceTarget(\"h\", 22);\nvar u = t with { Host = \"x\" };"));
		CSharpSourceFile unknown = Probe(InMethod("var x = items[0]; var u = x with { Host = \"other\" };"));
		FrozenSet<string> targets = TargetNamesWith("ResolveTarget");

		// Act
		IReadOnlyList<SourceViolation> chained = SatelliteBypassRules.Scan(chain, targets);
		IReadOnlyList<SourceViolation> made = SatelliteBypassRules.Scan(created, targets);
		IReadOnlyList<SourceViolation> untyped = SatelliteBypassRules.Scan(unknown, targets);

		// Assert
		Assert.Equal([(8, "satellite-bypass with-target"), (9, "satellite-bypass with-target")], chained.Select(static violation => (violation.Line, violation.Rule)));
		Assert.Equal([(7, "satellite-bypass new-device-target"), (8, "satellite-bypass with-target")], made.Select(static violation => (violation.Line, violation.Rule)));
		Assert.Contains("operand type cannot be determined", Assert.Single(untyped).Detail, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a satellite does not declare a member named <c>SafeMessage</c>: a method, a local function, a property, a field or an event (a delegate-typed member included): the scrubbing belongs to the runner, and a
	/// pass-through of the same name would satisfy the message check without scrubbing anything. The declaration is the finding, wherever the member is used from; a local variable of that name is not a declaration of one.
	/// </summary>
	/// <param name="members">The members of a probe class.</param>
	[Theory]
	[InlineData("public string SafeMessage(string? message) => message ?? string.Empty;")]
	[InlineData("public void Run() { string SafeMessage(string m) => m; _ = SafeMessage(\"x\"); }")]
	[InlineData("public Func<string, string> SafeMessage = static m => m;")]
	[InlineData("public string SafeMessage { get; } = string.Empty;")]
	[InlineData("public Func<string, string> SafeMessage { get; } = static m => m;")]
	[InlineData("public event Func<string, string>? SafeMessage;")]
	[InlineData("public event Func<string, string> SafeMessage { add { } remove { } }")]
	public void Scan_OnASatelliteThatDeclaresSafeMessage_ReportsTheDeclaration(string members)
	{
		// Arrange
		CSharpSourceFile file = Probe(InClass(members));

		// Act
		IReadOnlyList<SourceViolation> violations = SatelliteBypassRules.Scan(file, FrozenSet<string>.Empty);

		// Assert
		SourceViolation violation = Assert.Single(violations);
		Assert.Equal("satellite-bypass safe-message-declaration", violation.Rule);
		Assert.Equal(5, violation.Line);
		Assert.Contains("SafeMessage", violation.Detail, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies the shapes that the rule leaves alone: the facade calls that the satellites are meant to use, a failure whose message is exactly one call of <c>SafeMessage</c> (also through a parenthesis, a longer receiver, a
	/// named argument and an overload that carries the cause), a <c>Create</c> or <c>with</c> that belongs to another type, and the creation of other types, written plain or target-typed.
	/// </summary>
	/// <param name="statements">The statements of a method of a probe class.</param>
	[Theory]
	[InlineData("throw runner.CreateFailure(\"Sample/Echo\", target, code, \"text\", deviceMayHaveChanged: false);")]
	[InlineData("DeviceTarget target = runner.ResolveTarget(request.Connection);")]
	[InlineData("throw NetTillerFailure.Create(code, runner.SafeMessage(ex.Message));")]
	[InlineData("throw NetTillerFailure.Create(code, (runner.SafeMessage(ex.Message)), cause);")]
	[InlineData("throw NetTillerFailure.Create(code, context.Runner.SafeMessage(ex.Message));")]
	[InlineData("throw NetTillerFailure.Create(message: runner.SafeMessage(ex.Message), code: code);")]
	[InlineData("throw GoldBull.Workflow.NetTillerFailure.Create(code, runner.SafeMessage(ex.Message), rollback);")]
	[InlineData("throw OtherFailure.Create(code, ex.Message);")]
	[InlineData("throw NetTillerFailure.Other(code, ex.Message);")]
	[InlineData("string SafeMessage = runner.SafeMessage(ex.Message); throw NetTillerFailure.Create(code, runner.SafeMessage(SafeMessage));")]
	[InlineData("throw NetTillerFailure.Other(code, runner.SafeMessage(ex.Message));")]
	[InlineData("throw Create(code, ex.Message);")]
	[InlineData("DeviceStepRunOptions options = new(); DeviceStepRunOptions other = options with { ChangesDevice = false };")]
	[InlineData("List<int> items = new(); Dictionary<string, int> map = new() { [\"a\"] = 1 };")]
	[InlineData("DeviceStepRunOptions options = new DeviceStepRunOptions { ChangesDevice = false };")]
	[InlineData("DeviceStepRunOptions Target = new(); DeviceStepRunOptions other = Target with { ChangesDevice = true };")]
	[InlineData("InvalidOperationException e = new(\"x\"); throw e;")]
	[InlineData("var options = new DeviceStepRunOptions(); var other = options with { ChangesDevice = false };")]
	[InlineData("var current = Options(); var other = current with { ChangesDevice = false };")]
	[InlineData("DeviceStepRunOptions other = request?.Options with { ChangesDevice = false };")]
	[InlineData("DeviceStepRunOptions other = (DeviceStepRunOptions)source with { ChangesDevice = false };")]
	[InlineData("DeviceStepRunOptions other = (await runner.GetOptionsAsync()) with { ChangesDevice = false };")]
	[InlineData("DeviceStepRunOptions other = this with { ChangesDevice = false };")]
	[InlineData("DeviceStepRunOptions item = new(); var copy = item with { ChangesDevice = false }; var sizes = items.Select(item => 1);")]
	[InlineData("object snapshot = Pick(); var copy = snapshot with { ChangesDevice = false };")]
	public void Scan_OnAnAllowedShape_ReportsNothing(string statements)
	{
		// Arrange
		CSharpSourceFile file = Probe(InMethod(statements));

		// Act
		IReadOnlyList<SourceViolation> violations = SatelliteBypassRules.Scan(file, TargetNamesWith("Held", "Target", "ResolveTarget"));

		// Assert
		Assert.Empty(violations);
	}

	/// <summary>
	/// Verifies the choice that the scan makes about prose: a forbidden construct that is named in a comment, a documentation comment or a string literal of any kind (plain, verbatim, raw, the text of an interpolated string) is
	/// not a finding, because only code can bypass the facade.
	/// </summary>
	/// <param name="source">A probe source that names a forbidden construct only in prose.</param>
	[Theory]
	[InlineData("// throw new StepFailureException(\"x\");")]
	[InlineData("/* DeviceTarget t = new DeviceTarget(\"h\", 22); */")]
	[InlineData("/* new DurableTaskFailureException(\"x\") */")]
	[InlineData("string s = \"new StepFailureException(\";")]
	[InlineData("string s = @\"new DeviceTarget(\";")]
	[InlineData("string s = \"\"\"new DurableTaskFailureException(\"\"\";")]
	[InlineData("string s = $\"text new StepFailureException( {1} text\";")]
	[InlineData("string s = \"NetTillerFailure.Create(code, ex.Message)\";")]
	[InlineData("string s = \"a with { Host = 1 } on DeviceTarget t\";")]
	[InlineData("// DeviceTarget t = new(\"h\", 22);")]
	public void Scan_OnAForbiddenConstructInProse_ReportsNothing(string source)
	{
		// Arrange
		CSharpSourceFile file = Probe(InMethod(source + "\nstring after = string.Empty;"));
		CSharpSourceFile documented = Probe("namespace Probe;\n\n/// <summary>Do not call new StepFailureException(\"x\") or new DeviceTarget(\"h\", 22) here.</summary>\ninternal sealed class Documented { }\n");

		// Act
		IReadOnlyList<SourceViolation> violations = [.. SatelliteBypassRules.Scan(file, FrozenSet<string>.Empty), .. SatelliteBypassRules.Scan(documented, FrozenSet<string>.Empty)];

		// Assert
		Assert.Empty(violations);
	}

	/// <summary>
	/// Verifies the other half of that choice: the code inside an interpolation hole is code and is scanned (a creation, a failure with a message that is not safe), while a string literal inside a hole is still a string.
	/// </summary>
	[Fact]
	public void Scan_OnInterpolationHoles_ScansTheCodeAndBlanksTheStrings()
	{
		// Arrange
		CSharpSourceFile file = Probe(InMethod(
			"string a = $\"{new DeviceTarget(\"h\", 22)}\";\n"
			+ "string b = $\"{NetTillerFailure.Create(code, ex.Message)}\";\n"
			+ "string c = $\"{Describe(\"new StepFailureException(\")}\";\n"
			+ "string d = $\"{new StepFailureException(\"x\").Message} {Describe(\"inside\")}\";"));

		// Act
		IReadOnlyList<SourceViolation> violations = SatelliteBypassRules.Scan(file, FrozenSet<string>.Empty);

		// Assert
		Assert.Equal(
			["satellite-bypass new-device-target", "satellite-bypass failure-message", "satellite-bypass new-step-failure"],
			violations.Select(static violation => violation.Rule));
		Assert.Equal([7, 8, 10], violations.Select(static violation => violation.Line));
	}

	/// <summary>
	/// Verifies what a preprocessor-disabled region does to the two kinds of check: a plain creation in disabled text is still found (the text scan keeps it, so a violation cannot hide behind a directive), while the checks that need
	/// the syntax tree (a target-typed creation, a <c>with</c>, a failure message) do not see disabled text.
	/// </summary>
	[Fact]
	public void Scan_OnADisabledRegion_FindsTheTextChecksAndNotTheSyntaxChecks()
	{
		// Arrange
		CSharpSourceFile file = Probe(
			"namespace Probe;\n\ninternal sealed class Probe\n{\n\tpublic void Run()\n\t{\n#if false\n\t\tthrow new StepFailureException(\"x\");\n\t\tDeviceTarget t = new(\"h\", 22);\n\t\tthrow NetTillerFailure.Create(code, ex.Message);\n#endif\n\t}\n}\n");

		// Act
		IReadOnlyList<SourceViolation> violations = SatelliteBypassRules.Scan(file, FrozenSet<string>.Empty);

		// Assert
		SourceViolation violation = Assert.Single(violations);
		Assert.Equal("satellite-bypass new-step-failure", violation.Rule);
		Assert.Equal(8, violation.Line);
	}

	/// <summary>
	/// Verifies that every finding names the construct, the line of the file it is on, and that several bypasses in one file are all reported, in line order.
	/// </summary>
	[Fact]
	public void Scan_OnSeveralBypassesInOneFile_ReportsEachOnItsLineInOrder()
	{
		// Arrange
		CSharpSourceFile file = Probe(InMethod(
			"throw NetTillerFailure.Create(code, ex.Message);\n"
			+ "throw new DurableTaskFailureException(\"x\");\n"
			+ "DeviceTarget t = new(\"h\", 22);"));

		// Act
		IReadOnlyList<SourceViolation> violations = SatelliteBypassRules.Scan(file, FrozenSet<string>.Empty);

		// Assert
		Assert.Equal([(7, "satellite-bypass failure-message"), (8, "satellite-bypass new-durable-task-failure"), (9, "satellite-bypass implicit-new")], violations.Select(static violation => (violation.Line, violation.Rule)));
		Assert.Contains("SafeMessage", violations[0].Detail, StringComparison.Ordinal);
		Assert.Contains("DurableTaskFailureException", violations[1].Detail, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies how the names of the members that hold a device target are collected: the properties, fields and methods of any type whose declared type is <c>DeviceTarget</c> (also nullable or inside a task), the positional
	/// parameters of a record (class or struct), and no other member, the parameters of a method or a constructor of an ordinary type included.
	/// </summary>
	[Fact]
	public void CollectTargetNames_OnDeclaredMembers_ListsTheOnesThatHoldADeviceTarget()
	{
		// Arrange
		CSharpSourceFile source = Probe(
			"namespace Probe; public sealed class Holder { public DeviceTarget Target { get; init; } = default!; private DeviceTarget? _held; public DeviceTarget Resolve() => default!; "
			+ "public Task<DeviceTarget> ResolveAsync() => default!; public string Name { get; } = \"\"; public DeviceTargetBox Box { get; } = default!; public int Count; public void Use(DeviceTarget parameter) { } public Holder(DeviceTarget injected) { } } "
			+ "public sealed record Request(DeviceTarget Primary, string Label); public readonly record struct Pair(DeviceTarget? Left, int Count);");

		// Act
		FrozenSet<string> names = SatelliteBypassRules.CollectTargetNames([source]);

		// Assert
		Assert.Equal(["Left", "Primary", "Resolve", "ResolveAsync", "Target", "_held"], names.Order(StringComparer.Ordinal));
	}

	/// <summary>
	/// Verifies how the satellites are found from the tracked paths: the step layer and the activity layer of a pack under <c>src/nettiller</c> and under <c>samples</c>, and none of the façade projects, the contracts and cores of
	/// the packs, the test projects, the projects of other products or a layer outside those two folders; a path that is given twice, or with backslashes, is listed once.
	/// </summary>
	[Fact]
	public void FindSatelliteProjects_OnTrackedPaths_ListsTheLayersOfThePacksOnly()
	{
		// Arrange
		string[] paths =
		[
			"src/nettiller/Workflow/Steps/NetTiller.Workflow.Steps.csproj",
			"src/nettiller/DTFx/Activities/NetTiller.DTFx.Activities.csproj",
			"src/nettiller/Governance/Workflow/Steps/NetTiller.Governance.Workflow.Steps.csproj",
			"src/nettiller/Governance/Workflow/Abstractions/NetTiller.Governance.Workflow.Abstractions.csproj",
			"src/nettiller/Governance/NetTiller.Governance.csproj",
			"samples/NetTiller.Sample.DTFx/Activities/NetTiller.Sample.DTFx.Activities.csproj",
			"samples/NetTiller.Sample.Workflow/Steps/NetTiller.Sample.Workflow.Steps.csproj",
			"samples/NetTiller.Sample.Workflow/Steps/SampleSteps.cs",
			"samples/Web/NetTiller/Web.NetTiller.csproj",
			"test/nettiller/Samples/NetTiller.Sample.Workflow.Steps.Tests/NetTiller.Sample.Workflow.Steps.Tests.csproj",
			"src/servicenow/Workflow/Steps/ServiceNow.Workflow.Steps.csproj",
			"tools/NetTiller.Tool.Workflow.Steps/NetTiller.Tool.Workflow.Steps.csproj",
			"src/other/NetTiller.Acme.DTFx.Activities/NetTiller.Acme.DTFx.Activities.csproj",
			"samples\\NetTiller.Sample.Workflow\\Steps\\NetTiller.Sample.Workflow.Steps.csproj",
			"samples/NetTiller.Sample.DTFx/Activities/NetTiller.Sample.DTFx.Activities.csproj",
			"samples\\NetTiller.Back.Workflow\\Steps\\NetTiller.Back.Workflow.Steps.csproj",
		];

		// Act
		IReadOnlyList<string> projects = SatelliteBypassRules.FindSatelliteProjects(paths);

		// Assert
		Assert.Equal(
			[
				"samples/NetTiller.Back.Workflow/Steps/NetTiller.Back.Workflow.Steps.csproj",
				"samples/NetTiller.Sample.DTFx/Activities/NetTiller.Sample.DTFx.Activities.csproj",
				"samples/NetTiller.Sample.Workflow/Steps/NetTiller.Sample.Workflow.Steps.csproj",
				"src/nettiller/Governance/Workflow/Steps/NetTiller.Governance.Workflow.Steps.csproj",
			],
			projects);
	}

	/// <summary>
	/// Verifies, on the tree, that no step layer or activity layer of a pack (the sample satellites today) creates a step or activity failure itself, creates or copies a device target, or builds a failure from a message that did not
	/// pass through <c>SafeMessage</c>; and that the scan looks at what it should: both sample satellites with their sources, and neither façade project.
	/// </summary>
	[Fact]
	public void SatelliteLayers_OnTheTree_ShouldNotGoAroundTheFacade()
	{
		// Arrange
		string root = ProjectReferenceGraph.Instance.RepositoryRoot;
		IReadOnlyList<string> tracked = [.. RepositoryFiles.Enumerate(root, "src/nettiller"), .. RepositoryFiles.Enumerate(root, "samples")];
		IReadOnlyList<string> projects = SatelliteBypassRules.FindSatelliteProjects(tracked);
		Dictionary<string, List<CSharpSourceFile>> sources = projects.ToDictionary(
			static project => project,
			project => EngineSeamRules.SelectOwnFiles(project, tracked)
				.Where(static path => path.EndsWith(".cs", StringComparison.OrdinalIgnoreCase))
				.Select(path => CSharpSourceFile.Load(root, path))
				.ToList(),
			StringComparer.Ordinal);
		FrozenSet<string> targets = SatelliteBypassRules.CollectTargetNames(tracked.Where(static path => path.EndsWith(".cs", StringComparison.OrdinalIgnoreCase)).Select(path => CSharpSourceFile.Load(root, path)));

		// Act
		List<string> violations = [.. sources.Values.SelectMany(static files => files).SelectMany(file => SatelliteBypassRules.Scan(file, targets)).Select(static violation => violation.ToString())];

		// Assert
		Assert.Contains("samples/NetTiller.Sample.Workflow/Steps/NetTiller.Sample.Workflow.Steps.csproj", projects);
		Assert.Contains("samples/NetTiller.Sample.DTFx/Activities/NetTiller.Sample.DTFx.Activities.csproj", projects);
		Assert.DoesNotContain(projects, static project => project.EndsWith("/NetTiller.Workflow.Steps.csproj", StringComparison.Ordinal) || project.EndsWith("/NetTiller.DTFx.Activities.csproj", StringComparison.Ordinal));
		Assert.All(sources, static pair => Assert.NotEmpty(pair.Value));
		Assert.Contains(targets, static name => name == "ResolveTarget");
		Assert.True(violations.Count == 0, ViolationMessage.Describe("Satellite code that goes around the facade of its engine layer", violations));
	}

	private static string InMethod(string statements) => $"namespace Probe;\n\ninternal sealed class Probe\n{{\n\tpublic void Run()\n\t{{\n{statements}\n\t}}\n}}\n";

	private static string InClass(string members) => $"namespace Probe;\n\ninternal sealed class Probe\n{{\n{members}\n}}\n";

	private static CSharpSourceFile Probe(string text) => CSharpSourceFile.Parse(PROBE_PATH, text);

	private static FrozenSet<string> TargetNamesWith(params string[] names) =>
		SatelliteBypassRules.CollectTargetNames([CSharpSourceFile.Parse("src/nettiller/Probe/Targets.cs", TARGET_MEMBERS), .. names.Select(static name => CSharpSourceFile.Parse($"src/nettiller/Probe/{name}.cs", $"namespace Probe; public sealed class {name}Holder {{ public DeviceTarget {name} {{ get; }} = default!; }}"))]);
}
