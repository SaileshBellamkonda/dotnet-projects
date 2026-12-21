// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.RestConf.DTFx.Activities;

/// <summary>
/// Reads the failure cases that the two layers of the RESTCONF pack, the workflow steps and the Durable Task activities, must report with the same code: what the client raises, and the code, the retry advice and the rollback token that the layer reports for it.
/// </summary>
/// <remarks>
/// <para>
/// The cases are data, in <c>Parity/RestConfParityCases.json</c>. The workflow test project owns the file and the Durable Task test project links it (a test project may not link a source file, so the file is data and each project has its own small reader, which is
/// this class and its twin in the workflow test project). The theories of both layers read their rows from it, so a code cannot be changed for one layer without the other layer's test failing on the same row. The exceptions are those that the real client raises (the table of the package tests,
/// <c>RestConfErrorMapperTests.EveryStatus_IsClassified</c>, pins them): the type of the mapper, whether it can be retried, and the impact on the device, which is Unknown for a status that does not say that the device refused the request and None for a refusal that
/// proves that nothing ran.
/// </para>
/// </remarks>
internal static class RestConfParityCases
{
	private static readonly JsonNode _cases = JsonNode.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Parity", "RestConfParityCases.json")))!;

	/// <summary>Gets the names of the six operations, in the order of the contract.</summary>
	/// <value>The names.</value>
	internal static string[] Verbs { get; } = Strings("verbs");

	/// <summary>Gets the names of the four operations that can change the device.</summary>
	/// <value>The names.</value>
	internal static string[] Writes { get; } = Strings("writes");

	/// <summary>Gets every kind of failure of the client for every operation.</summary>
	/// <value>The operation, the kind of failure (see <see cref="Failure"/>) and the code that the layer reports.</value>
	internal static TheoryData<string, string, string> ErrorTable
	{
		get
		{
			TheoryData<string, string, string> rows = [];
			foreach (string verb in Verbs)
			{
				foreach (JsonNode row in _cases["errorTable"]!.AsArray().Select(static row => row!))
				{
					rows.Add(verb, (string)row["kind"]!, (string)row["code"]!);
				}
			}

			return rows;
		}
	}

	/// <summary>Gets what a write that was answered with a failure status reaches a layer as, for every operation that sends a write.</summary>
	/// <value>The operation, the status of the answer (see <see cref="AfterWrite"/>), the code that the layer reports, whether a retry policy that reads the code must not repeat it, and whether the failure carries the rollback token.</value>
	internal static TheoryData<string, string, string, bool, bool> WriteFailures
	{
		get
		{
			TheoryData<string, string, string, bool, bool> rows = [];
			foreach (JsonNode row in _cases["writeFailures"]!.AsArray().Select(static row => row!))
			{
				rows.Add((string)row["verb"]!, (string)row["status"]!, (string)row["code"]!, (bool)row["notRetriable"]!, (bool)row["token"]!);
			}

			return rows;
		}
	}

	/// <summary>Gets what a plain server error that the client raised after the request was sent makes of each operation.</summary>
	/// <value>The operation and whether the layer reports that the change may have been applied (<c>UnknownAfterChange</c>, not retriable, with the rollback token); for the others the code stays <c>Unknown</c>.</value>
	internal static TheoryData<string, bool> ServerErrors
	{
		get
		{
			TheoryData<string, bool> rows = [];
			foreach (JsonNode row in _cases["serverErrors"]!.AsArray().Select(static row => row!))
			{
				rows.Add((string)row["verb"]!, (bool)row["changed"]!);
			}

			return rows;
		}
	}

	/// <summary>Creates the exception that the client raises for a kind of failure of the error table.</summary>
	/// <param name="kind">The kind, a row of <see cref="ErrorTable"/>.</param>
	/// <returns>The exception.</returns>
	internal static Exception Failure(string kind)
		=> Create(_cases["errorTable"]!.AsArray().Single(row => (string)row!["kind"]! == kind)!["exception"]!);

	/// <summary>Creates the exception that the client raises for a write that was answered with a failure status, after the operation runner marked the write as sent.</summary>
	/// <param name="status">The status, a row of <see cref="WriteFailures"/>.</param>
	/// <returns>The exception: the type of the mapper, never retriable by itself, with an impact that is Unknown for a status that does not say that the device refused, and None for a refusal that proves that nothing ran.</returns>
	internal static NetTillerException AfterWrite(string status)
		=> (NetTillerException)Create(_cases["writeFailureExceptions"]!.AsArray().Single(row => (string)row!["status"]! == status)!["exception"]!);

	private static string[] Strings(string name) => [.. _cases[name]!.AsArray().Select(static value => (string)value!)];

	// The type is looked up by name among the public exceptions of NetTiller.Core and built with its message; the retry flag, the impact and the refusal flag are set only where the case names them, so a type keeps its own defaults otherwise.
	private static Exception Create(JsonNode description)
	{
		Type type = typeof(NetTillerException).Assembly.GetExportedTypes().Single(candidate => candidate.Name == (string)description["type"]!);
		Exception exception = (Exception)Activator.CreateInstance(type, (string)description["message"]!)!;
		if (description["isRetriable"] is { } retriable)
		{
			type.GetProperty(nameof(NetTillerException.IsRetriable))!.SetValue(exception, (bool)retriable);
		}

		if (description["impact"] is { } impact)
		{
			type.GetProperty(nameof(NetTillerException.DeviceStateImpact))!.SetValue(exception, Enum.Parse<DeviceStateImpact>((string)impact!));
		}

		if (description["isDeviceRefusal"] is { } refusal)
		{
			type.GetProperty(nameof(DeviceAuthenticationException.IsDeviceRefusal))!.SetValue(exception, (bool)refusal);
		}

		return exception;
	}
}
