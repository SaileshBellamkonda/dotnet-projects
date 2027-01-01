// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Frozen;

namespace GoldBull.AgentDotNet.Execution.Diagnostics;

/// <summary>
/// Holds a one-line hint for common compiler, NuGet and MSBuild codes.
/// </summary>
public static class FixHintCatalog
{
	private static readonly FrozenDictionary<string, string> _hints = new Dictionary<string, string>(StringComparer.Ordinal)
	{
		["CS0019"] = "The operator does not apply to these types; convert an operand or use another operator.",
		["CS0029"] = "Convert the value or change the declared type.",
		["CS0101"] = "The namespace declares this name twice; rename or remove one, or make both partial.",
		["CS0103"] = "Check the spelling, declare the name, or add the using directive or reference that brings it.",
		["CS0111"] = "The type declares this member twice with the same parameters; remove or change one.",
		["CS0117"] = "The type has no member of this name; check the spelling and the referenced version.",
		["CS0120"] = "Use an instance to reach the member, or make the member static.",
		["CS0122"] = "The member is not accessible from here; use a public member or change its accessibility.",
		["CS0161"] = "Return a value or throw on every path.",
		["CS0165"] = "Assign the local on every path before it is read.",
		["CS0168"] = "Remove the unused variable.",
		["CS0219"] = "Remove the variable or use its value.",
		["CS0234"] = "Add the project or package reference that has the namespace, or correct the name.",
		["CS0246"] = "Add the using directive or the reference that has the type, or correct the name.",
		["CS0266"] = "Add an explicit conversion or change the declared type.",
		["CS0534"] = "Implement the inherited abstract member, or make the class abstract.",
		["CS0535"] = "Implement the missing interface member.",
		["CS0618"] = "Replace the obsolete member with the one its message names.",
		["CS1002"] = "Add the missing semicolon.",
		["CS1061"] = "The type has no such member; check the spelling or add the using directive of the extension method.",
		["CS1501"] = "No overload takes this number of arguments; check the signature.",
		["CS1503"] = "Convert the argument to the parameter type.",
		["CS1513"] = "Add the missing closing brace.",
		["CS1591"] = "Add an XML documentation comment to the public member.",
		["CS1998"] = "Await something in the method, or remove the async modifier.",
		["CS4014"] = "Await the call, or keep the task and handle it.",
		["CS7036"] = "Pass the required argument that is missing.",
		["CS8600"] = "Allow null in the declared type or check the value before the assignment.",
		["CS8602"] = "Check for null before the member access.",
		["CS8603"] = "Return a value that is not null, or make the return type nullable.",
		["CS8604"] = "Check the argument for null, or make the parameter nullable.",
		["CS8618"] = "Initialize the member, mark it required, or make it nullable.",
		["CS8625"] = "Pass a value instead of null, or make the type nullable.",
		["MSB1003"] = "Name the project or solution file; the folder holds none.",
		["MSB1009"] = "Check the path of the project file.",
		["MSB3021"] = "The file could not be copied; stop the process that locks it.",
		["MSB3027"] = "The file could not be copied; stop the process that locks it.",
		["MSB4019"] = "Correct the path of the imported file, or install the SDK or workload that brings it.",
		["MSB4025"] = "Repair the XML of the project file.",
		["NETSDK1004"] = "Restore the project before the build.",
		["NETSDK1045"] = "Install a .NET SDK that supports the target framework, or check global.json.",
		["NU1004"] = "The lock file no longer matches; restore without locked mode and commit the lock file.",
		["NU1008"] = "Remove the Version from the PackageReference; central package management sets it.",
		["NU1010"] = "Add a PackageVersion item for the package to the central package file.",
		["NU1101"] = "Check the package id and the configured package sources.",
		["NU1102"] = "Choose a version that a configured source has.",
		["NU1605"] = "A package would be downgraded; raise the direct version to at least the one required.",
		["NU1701"] = "The package was restored for .NET Framework; choose a version that supports the target framework.",
		["NU1903"] = "The package has a known high severity vulnerability; update it.",
	}.ToFrozenDictionary(StringComparer.Ordinal);

	/// <summary>
	/// Finds the hint for a diagnostic code.
	/// </summary>
	/// <param name="id">The diagnostic code.</param>
	/// <returns>The hint, or <see langword="null"/> when none is known.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="id"/> is <see langword="null"/>.</exception>
	public static string? Find(string id)
	{
		ArgumentNullException.ThrowIfNull(id);
		return _hints.GetValueOrDefault(id);
	}
}
