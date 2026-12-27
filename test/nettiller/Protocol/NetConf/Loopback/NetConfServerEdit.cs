// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Xml.Linq;

using static GoldBull.NetTiller.Protocol.NetConf.Loopback.NetConfServerElements;

namespace GoldBull.NetTiller.Protocol.NetConf.Loopback;

/// <summary><c>edit-config</c> (RFC 6241 section 7.2), <c>validate</c> (section 8.6) and <c>discard-changes</c> (section 8.3.4.2).</summary>
internal static class NetConfServerEdit
{
	private static readonly string[] _operations = ["merge", "replace", "create", "delete", "remove", "none"];

	public static XElement[] Edit(NetConfLoopbackServer server, uint session, XElement operation)
	{
		string? target = Choice(operation, "target");
		if (target is not ("running" or "candidate"))
		{
			return [Error("invalid-value")];
		}

		if (!server.Has(target == "running" ? "writable-running:1.0" : "candidate:1.0"))
		{
			return [Error("operation-not-supported")];
		}

		if (server.Locks.HeldByAnother(target, session))
		{
			return [Error("in-use")];
		}

		if (operation.Element(Base + "config") is not { } config)
		{
			return [Error("missing-element")];
		}

		string standard = Text(operation, "default-operation") ?? "merge";
		string? testOption = Text(operation, "test-option");
		string errorOption = Text(operation, "error-option") ?? "stop-on-error";
		if (standard is not ("merge" or "replace" or "none") || testOption is not (null or "test-then-set" or "set" or "test-only")
			|| errorOption is not ("stop-on-error" or "continue-on-error" or "rollback-on-error"))
		{
			return [Error("invalid-value")];
		}

		if ((testOption is not null && !server.Has("validate:1.1")) || (errorOption == "rollback-on-error" && !server.Has("rollback-on-error:1.0")))
		{
			return [Error("operation-not-supported")];
		}

		XElement store = new(server.Datastores[target]);
		if (standard == "replace")
		{
			store.RemoveNodes();
		}

		List<XElement> errors = [];
		foreach (XElement element in config.Elements())
		{
			Apply(store, element, standard == "replace" ? "merge" : standard, errors, errorOption != "continue-on-error");
			if (errors.Count > 0 && errorOption != "continue-on-error")
			{
				break;
			}
		}

		// Test-then-set is the default of a server with :validate:1.1.
		if (testOption != "set" && server.Has("validate:1.1") && server.RejectsConfig(store))
		{
			return [Error("operation-failed", "application")];
		}

		if (testOption != "test-only" && (errors.Count == 0 || errorOption != "rollback-on-error"))
		{
			server.Datastores[target] = store;
		}

		return errors.Count > 0 ? [.. errors] : [Ok()];
	}

	public static XElement[] Validate(NetConfLoopbackServer server, XElement operation)
	{
		if (!server.Has("validate:1.1"))
		{
			return [Error("operation-not-supported")];
		}

		XElement? source = operation.Element(Base + "source")?.Elements().FirstOrDefault();
		if (source is null || (source.Name.LocalName != "config" && !NetConfServerDatastore.Exists(server, source.Name.LocalName)))
		{
			return [Error("invalid-value")];
		}

		XElement config = source.Name.LocalName == "config" ? source : server.Datastores[source.Name.LocalName];
		return server.RejectsConfig(config) ? [Error("operation-failed", "application")] : [Ok()];
	}

	public static XElement[] Discard(NetConfLoopbackServer server, uint session)
	{
		if (!server.Has("candidate:1.0"))
		{
			return [Error("operation-not-supported")];
		}

		if (server.Locks.HeldByAnother("candidate", session))
		{
			return [Error("in-use")];
		}

		server.Datastores["candidate"] = new(server.Datastores["running"]);
		return [Ok()];
	}

	// One node of the configuration against the children of one node of the store. Erratum 4066: a node without an operation has that of its parent.
	private static void Apply(XElement parent, XElement edit, string inherited, List<XElement> errors, bool stopAtFirst)
	{
		string operation = (string?)edit.Attribute(Base + "operation") ?? inherited;
		if (!_operations.Contains(operation, StringComparer.Ordinal))
		{
			errors.Add(Error("bad-attribute", "application"));
			return;
		}

		XElement? existing = Find(parent, edit);
		switch (operation)
		{
			case "create" when existing is not null:
				errors.Add(Error("data-exists", "application"));
				break;
			case "create":
				parent.Add(Clean(edit));
				break;
			case "delete" when existing is null:
				errors.Add(Error("data-missing", "application"));
				break;
			case "delete" or "remove":
				existing?.Remove();
				break;
			case "replace":
				if (existing is null)
				{
					parent.Add(Clean(edit));
				}
				else
				{
					existing.ReplaceWith(Clean(edit));
				}

				break;
			default:
				if (existing is null)
				{
					if (operation == "none")
					{
						errors.Add(Error("data-missing", "application"));
						return;
					}

					existing = new(edit.Name, Attributes(edit), edit.HasElements ? null : edit.Value);
					parent.Add(existing);
				}
				else if (!edit.HasElements && !existing.HasElements && operation == "merge")
				{
					existing.Value = edit.Value;
				}

				foreach (XElement child in edit.Elements())
				{
					if (stopAtFirst && errors.Count > 0)
					{
						return;
					}

					Apply(existing, child, operation, errors, stopAtFirst);
				}

				break;
		}
	}

	// Without a data model an entry of a list is known by its name leaf.
	private static XElement? Find(XElement parent, XElement edit)
	{
		XName key = edit.Name.Namespace + "name";
		return edit.Element(key) is { } name
			? parent.Elements(edit.Name).FirstOrDefault(element => element.Element(key)?.Value == name.Value)
			: parent.Element(edit.Name);
	}

	private static IEnumerable<XAttribute> Attributes(XElement element) =>
		element.Attributes().Where(static attribute => !attribute.IsNamespaceDeclaration && attribute.Name.Namespace != Base);

	private static XElement Clean(XElement element) =>
		new(element.Name,
			Attributes(element),
			element.HasElements
				? element.Elements().Where(static child => (string?)child.Attribute(Base + "operation") is not ("delete" or "remove")).Select(Clean)
				: element.Nodes());
}
