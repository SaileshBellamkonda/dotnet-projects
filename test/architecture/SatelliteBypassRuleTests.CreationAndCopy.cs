// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Architecture;

public partial class SatelliteBypassRuleTests
{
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
}
