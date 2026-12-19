// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Sap.GuiScripting.Testing.Internal;

/// <summary>
/// The parts of a component ID such as <c>/app/con[0]/ses[0]/wnd[0]/usr/txtRSYST-BNAME</c>.
/// </summary>
internal static class MockIds
{
	private static readonly string[] _namePrefixes = ["ctxt", "tabs", "tabp", "cntl", "txt", "pwd", "btn", "chk", "rad", "cmb", "lbl", "tbl"];

	internal static string WithoutSession(string id)
	{
		int window = id.StartsWith("/app/", StringComparison.Ordinal) ? id.IndexOf("/wnd[", StringComparison.Ordinal) : -1;
		return window < 0 ? id : id[(window + 1)..];
	}

	internal static string Relative(string id)
	{
		string path = WithoutSession(id);
		if (!path.StartsWith("wnd[", StringComparison.Ordinal))
		{
			return path;
		}

		int slash = path.IndexOf('/', StringComparison.Ordinal);
		return slash < 0 ? string.Empty : path[(slash + 1)..];
	}

	internal static string Parent(string path)
	{
		int slash = path.LastIndexOf('/');
		return slash < 0 ? string.Empty : path[..slash];
	}

	internal static string Name(string path)
	{
		string segment = path[(path.LastIndexOf('/') + 1)..];
		string? prefix = Array.Find(_namePrefixes, candidate => segment.Length > candidate.Length && segment.StartsWith(candidate, StringComparison.Ordinal));
		return prefix is null ? segment : segment[prefix.Length..];
	}

	internal static SapGuiComponentType ContainerType(string path)
	{
		string segment = path[(path.LastIndexOf('/') + 1)..];
		return segment switch
		{
			"usr" => SapGuiComponentType.UserArea,
			"mbar" => SapGuiComponentType.Menubar,
			"shellcont" => SapGuiComponentType.ContainerShell,
			_ when segment.StartsWith("tbar[", StringComparison.Ordinal) => SapGuiComponentType.Toolbar,
			_ when segment.StartsWith("menu[", StringComparison.Ordinal) => SapGuiComponentType.Menu,
			_ when segment.StartsWith("tabs", StringComparison.Ordinal) => SapGuiComponentType.TabStrip,
			_ when segment.StartsWith("tabp", StringComparison.Ordinal) => SapGuiComponentType.Tab,
			_ when segment.StartsWith("cntl", StringComparison.Ordinal) => SapGuiComponentType.CustomControl,
			_ => SapGuiComponentType.SimpleContainer,
		};
	}
}
