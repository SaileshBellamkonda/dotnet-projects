// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Architecture;

/// <summary>
/// Tests of the rule that the core holds no default port of a protocol: no integer literal 22 or 23 assigned to, returned as or compared with a member, local or parameter whose name ends in <c>Port</c>. The probes prove that
/// the rule fails on each form of the three and stays quiet on the names and values that look alike.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public class CorePortRuleTests
{
	private const string PROBE_PATH = "src/nettiller/Core/Probe.cs";

	/// <summary>
	/// Verifies which names count as a port name: a last word of <c>port</c> in camel case, Pascal case, with an acronym in front or in upper snake case, and exactly <c>port</c> or <c>PORT</c>; and that a name that only ends in the
	/// same letters (<c>Transport</c>, <c>Report</c>), names a plural or goes on after the word does not.
	/// </summary>
	/// <param name="name">The identifier.</param>
	/// <param name="expected">Whether it is a port name.</param>
	[Theory]
	[InlineData("port", true)]
	[InlineData("Port", true)]
	[InlineData("PORT", true)]
	[InlineData("DefaultPort", true)]
	[InlineData("defaultPort", true)]
	[InlineData("_defaultPort", true)]
	[InlineData("sshPort", true)]
	[InlineData("SSHPort", true)]
	[InlineData("DEFAULT_PORT", true)]
	[InlineData("telnet_port", true)]
	[InlineData("Transport", false)]
	[InlineData("transport", false)]
	[InlineData("Report", false)]
	[InlineData("Support", false)]
	[InlineData("Import", false)]
	[InlineData("Airport", false)]
	[InlineData("Ports", false)]
	[InlineData("portNumber", false)]
	[InlineData("PortNumber", false)]
	[InlineData("Port2", false)]
	[InlineData("TRANSPORT", false)]
	[InlineData("", false)]
	public void IsPortName_OnAnIdentifier_JudgesTheLastWord(string name, bool expected)
	{
		// Arrange

		// Act
		bool isPort = CorePortRules.IsPortName(name);

		// Assert
		Assert.Equal(expected, isPort);
	}

	/// <summary>
	/// Verifies that a protocol default port written in code is reported once, whichever form it takes: an assignment (to a member, in an object initializer or in a <c>with</c> expression), a declaration or initializer of a local,
	/// a constant, a property or a parameter default, a named argument, a comparison or pattern, a <c>switch</c> label, and a value reached through a cast, a parenthesis, a conditional, a coalesce or a switch arm, in decimal,
	/// hexadecimal or digit-separated form.
	/// </summary>
	/// <param name="statements">The statements of a method of a probe class.</param>
	[Theory]
	[InlineData("options.Port = 22;")]
	[InlineData("Port = 23;")]
	[InlineData("this.port = 22;")]
	[InlineData("options.SshPort ??= 22;")]
	[InlineData("int port = 22;")]
	[InlineData("const int DEFAULT_PORT = 22;")]
	[InlineData("int? sshPort = (int?)22;")]
	[InlineData("ushort telnetPort = checked((ushort)23);")]
	[InlineData("int port = (22);")]
	[InlineData("int port = 0x16;")]
	[InlineData("int port = 2_2;")]
	[InlineData("long port = 22L;")]
	[InlineData("Device device = new Device { Port = 22 };")]
	[InlineData("device = device with { Port = 23 };")]
	[InlineData("int port = enabled ? 22 : 80;")]
	[InlineData("int port = configured ?? 22;")]
	[InlineData("int port = kind switch { 1 => 22, _ => 0 };")]
	[InlineData("Connect(host, port: 22);")]
	[InlineData("if (port == 22) { }")]
	[InlineData("if (23 != Port) { }")]
	[InlineData("if (device.Port == 22) { }")]
	[InlineData("bool known = port >= 22;")]
	[InlineData("bool known = (ushort)22 == defaultPort;")]
	[InlineData("bool ssh = port is 22;")]
	[InlineData("bool ssh = port is not 22;")]
	[InlineData("switch (port) { case 22: break; }")]
	[InlineData("string name = port switch { 22 => \"a\", _ => \"b\" };")]
	[InlineData("switch (port) { case 22 when ready: break; }")]
	[InlineData("switch (port) { case 22 or 80: break; }")]
	[InlineData("uint port = 22u;")]
	[InlineData("ulong port = 22UL;")]
	[InlineData("if (device?.Port == 22) { }")]
	[InlineData("if (23 != device?.Port) { }")]
	[InlineData("if (request?.Device?.Port == 23) { }")]
	[InlineData("bool ssh = device?.Port is 22;")]
	[InlineData("bool ssh = device is { Port: 22 };")]
	[InlineData("bool ssh = device is (Port: 22, _);")]
	[InlineData("bool ssh = device is { Target.Port: 22 };")]
	[InlineData("bool ssh = device is { SshPort: > 21 and < 23 };")]
	[InlineData("bool ssh = device is { Name: \"x\", Port: 22 };")]
	[InlineData("string name = device switch { { Port: 22 } => \"a\", _ => \"b\" };")]
	[InlineData("switch (device) { case { Port: 22 }: break; }")]
	[InlineData("if (device is not { Port: 22 }) { }")]
	public void Scan_OnAProtocolDefaultPort_ReportsItOnce(string statements)
	{
		// Arrange
		CSharpSourceFile file = Probe(InMethod(statements));

		// Act
		IReadOnlyList<SourceViolation> violations = CorePortRules.Scan(file);

		// Assert
		SourceViolation violation = Assert.Single(violations);
		Assert.Equal("core-port-literal", violation.Rule);
		Assert.Equal(PROBE_PATH, violation.File);
		Assert.Equal(7, violation.Line);
	}

	/// <summary>
	/// Verifies the members that hand a protocol default port back or hold it: a method, an expression-bodied member, a property with a getter, a property initializer, a constant field, a parameter default and a local function,
	/// all named for a port.
	/// </summary>
	/// <param name="members">The members of a probe class.</param>
	[Theory]
	[InlineData("public int DefaultPort() { return 22; }")]
	[InlineData("public int GetPort() => 23;")]
	[InlineData("public int DefaultPort => 22;")]
	[InlineData("public int DefaultPort { get { return 22; } }")]
	[InlineData("public int DefaultPort { get => 23; }")]
	[InlineData("public int DefaultPort() { if (flag) { return 23; } return 0; }")]
	[InlineData("public int Port { get; } = 22;")]
	[InlineData("public int Port { get; init; } = 23;")]
	[InlineData("private const int SSH_PORT = 22;")]
	[InlineData("private static readonly int _port = 23;")]
	[InlineData("public void Connect(string host, int port = 22) { }")]
	[InlineData("public void Run() { int DefaultPort() => 22; _ = DefaultPort(); }")]
	[InlineData("public int Port() { return flag ? 22 : 0; }")]
	[InlineData("public void Run() { int DefaultPort() { return 22; } _ = DefaultPort(); }")]
	public void Scan_OnAMemberThatHandsBackAProtocolDefaultPort_ReportsIt(string members)
	{
		// Arrange
		CSharpSourceFile file = Probe(InClass(members));

		// Act
		IReadOnlyList<SourceViolation> violations = CorePortRules.Scan(file);

		// Assert
		SourceViolation violation = Assert.Single(violations);
		Assert.Equal("core-port-literal", violation.Rule);
	}

	/// <summary>
	/// Verifies the shapes that are not a protocol default port: other values, other names (also names that only end in the letters of the word), a literal that is not an integer, a value that is not a literal, a literal in the
	/// argument of a call, a literal returned from a member that is not named for a port, and the words in a comment or a string.
	/// </summary>
	/// <param name="statements">The statements of a method of a probe class.</param>
	[Theory]
	[InlineData("int port = 2222;")]
	[InlineData("int port = 0;")]
	[InlineData("int port = 220;")]
	[InlineData("int port = 0x17F;")]
	[InlineData("int count = 22;")]
	[InlineData("int timeout = 23;")]
	[InlineData("int transport = 22;")]
	[InlineData("int report = 23;")]
	[InlineData("options.Support = 22;")]
	[InlineData("options.Port = configured;")]
	[InlineData("Port = DEFAULT_PORT;")]
	[InlineData("string port = \"22\";")]
	[InlineData("double port = 22.5;")]
	[InlineData("int port = Math.Max(22, 1);")]
	[InlineData("int port = enabled ? 80 : 443;")]
	[InlineData("Connect(host, count: 22);")]
	[InlineData("Connect(host, 22);")]
	[InlineData("if (count == 22) { }")]
	[InlineData("if (port == 2222) { }")]
	[InlineData("bool ok = port is 80;")]
	[InlineData("bool ok = device is { Port: 80 };")]
	[InlineData("bool ok = device is { Count: 22 };")]
	[InlineData("bool ok = device is { Port: var known };")]
	[InlineData("bool ok = device is { Transport: 22 };")]
	[InlineData("if (device?.Count == 22) { }")]
	[InlineData("if (device?.Port == 2222) { }")]
	[InlineData("ulong port = 220UL;")]
	[InlineData("switch (count) { case 22: break; }")]
	[InlineData("string name = count switch { 22 => \"a\", _ => \"b\" };")]
	[InlineData("// options.Port = 22;")]
	[InlineData("string text = \"Port = 22\";")]
	[InlineData("/* int port = 23; */")]
	public void Scan_OnAShapeThatIsNotAProtocolDefaultPort_ReportsNothing(string statements)
	{
		// Arrange
		CSharpSourceFile file = Probe(InMethod(statements + "\nint after = 1;"));

		// Act
		IReadOnlyList<SourceViolation> violations = CorePortRules.Scan(file);

		// Assert
		Assert.Empty(violations);
	}

	/// <summary>
	/// Verifies that a literal returned from a member that is not named for a port, or from a lambda, is not a default port, and that a member named for a port may return anything else.
	/// </summary>
	/// <param name="members">The members of a probe class.</param>
	[Theory]
	[InlineData("public int Size() { return 22; }")]
	[InlineData("public int Size() => 23;")]
	[InlineData("public int Size => 22;")]
	[InlineData("public int Transport() => 22;")]
	[InlineData("public int Port() => helper.Next();")]
	[InlineData("public int Port() { return 2222; }")]
	[InlineData("public Func<int> Source() => () => 22;")]
	[InlineData("public Func<int> Port() { return () => { return 22; }; }")]
	[InlineData("public Func<int> DefaultPort { get { return () => { return 23; }; } }")]
	[InlineData("public int Count { get; } = 22;")]
	[InlineData("public void Connect(string host, int retries = 22) { }")]
	public void Scan_OnAMemberThatIsNotAProtocolDefaultPort_ReportsNothing(string members)
	{
		// Arrange
		CSharpSourceFile file = Probe(InClass(members));

		// Act
		IReadOnlyList<SourceViolation> violations = CorePortRules.Scan(file);

		// Assert
		Assert.Empty(violations);
	}

	/// <summary>
	/// Verifies that every literal is a finding of its own, in line order, and that the finding names the member and the value.
	/// </summary>
	[Fact]
	public void Scan_OnSeveralLiterals_ReportsEachOnItsLineAndNamesTheValue()
	{
		// Arrange
		CSharpSourceFile file = Probe(InMethod("options.Port = 22;\nbool both = port is 22 or 23;\nTelnetPort = 23;"));

		// Act
		IReadOnlyList<SourceViolation> violations = CorePortRules.Scan(file);

		// Assert
		Assert.Equal([7, 8, 8, 9], violations.Select(static violation => violation.Line));
		Assert.Contains("'Port'", violations[0].Detail, StringComparison.Ordinal);
		Assert.Contains("22", violations[0].Detail, StringComparison.Ordinal);
		Assert.Contains("'TelnetPort'", violations[3].Detail, StringComparison.Ordinal);
		Assert.Contains("23", violations[3].Detail, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies, on the tree, that the core holds no protocol default port, and that the scan reads the core: its sources are found, and the client of the core is one of them.
	/// </summary>
	[Fact]
	public void Core_OnTheTree_ShouldHoldNoProtocolDefaultPort()
	{
		// Arrange
		string root = ProjectReferenceGraph.Instance.RepositoryRoot;
		List<CSharpSourceFile> files =
		[
			.. RepositoryFiles.Enumerate(root, CorePortRules.SCAN_ROOT)
				.Where(static path => path.EndsWith(".cs", StringComparison.OrdinalIgnoreCase))
				.Select(path => CSharpSourceFile.Load(root, path)),
		];

		// Act
		List<string> violations = [.. files.SelectMany(static file => CorePortRules.Scan(file)).Select(static violation => violation.ToString())];

		// Assert
		Assert.Contains(files, static file => file.RelativePath == "src/nettiller/Core/NetTillerClient.cs");
		Assert.True(files.Count > 100, $"Only {files.Count} sources were scanned.");
		Assert.True(violations.Count == 0, ViolationMessage.Describe("Protocol default ports in the core", violations));
	}

	private static string InMethod(string statements) => $"namespace Probe;\n\ninternal sealed class Probe\n{{\n\tpublic void Run()\n\t{{\n{statements}\n\t}}\n}}\n";

	private static string InClass(string members) => $"namespace Probe;\n\ninternal sealed class Probe\n{{\n{members}\n}}\n";

	private static CSharpSourceFile Probe(string text) => CSharpSourceFile.Parse(PROBE_PATH, text);
}
