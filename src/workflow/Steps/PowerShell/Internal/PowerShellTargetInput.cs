// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json;

namespace GoldBull.Workflow.Steps.PowerShell.Internal;

/// <summary>Writes the target of the input object of the wrapper.</summary>
internal static class PowerShellTargetInput
{
	/// <summary>Writes the member <c>target</c>, or nothing for a run on the worker.</summary>
	/// <param name="writer">The writer, inside the input object.</param>
	/// <param name="target">The target, or <see langword="null"/>.</param>
	public static void Write(Utf8JsonWriter writer, PowerShellTarget? target)
	{
		if (target is null)
		{
			return;
		}

		writer.WriteStartObject("target");
		writer.WriteString("type", target.Type);
		writer.WriteString("host", target.Host);
		writer.WriteNumber("port", target.Port);
		writer.WriteString("userName", target.UserName);
		writer.WriteString("keyFile", target.KeyFile);
		writer.WriteString("knownHostsFile", target.KnownHostsFile);
		writer.WriteString("password", target.Password);
		writer.WriteBoolean("useSsl", target.UseSsl);
		writer.WriteEndObject();
	}
}
