// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store;

/// <summary>
/// The severity of a stored log entry.
/// </summary>
/// <remarks>
/// The names and numbers are those of <c>Microsoft.Extensions.Logging.LogLevel</c>, which this dependency-free project
/// cannot reference. The numbers are stored, so they must not change.
/// </remarks>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum WorkflowLogLevel
{
	/// <summary>The most detailed messages.</summary>
	Trace = 0,

	/// <summary>Messages useful while investigating.</summary>
	Debug = 1,

	/// <summary>The general flow of the work.</summary>
	Information = 2,

	/// <summary>Something unexpected that did not stop the work.</summary>
	Warning = 3,

	/// <summary>A failure of the current operation.</summary>
	Error = 4,

	/// <summary>A failure that needs immediate attention.</summary>
	Critical = 5,
}
