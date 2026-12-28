// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Xml.Linq;

using static GoldBull.NetTiller.Protocol.NetConf.Loopback.NetConfServerElements;

namespace GoldBull.NetTiller.Protocol.NetConf.Loopback;

/// <summary>
/// The datastores as XML trees, and the operations that read or replace a whole one (RFC 6241 sections 7.1, 7.3, 7.4 and 7.7). The elements of a store are the children of its root.
/// </summary>
internal sealed class NetConfServerDatastore
{
	private readonly Dictionary<string, XElement> _stores = new(StringComparer.Ordinal)
	{
		["running"] = new("store"),
		["candidate"] = new("store"),
		["startup"] = new("store"),
		["state"] = new("store"),
	};

	public bool CandidateChanged => !XNode.DeepEquals(_stores["candidate"], _stores["running"]);

	public XElement this[string name]
	{
		get => _stores[name];
		set => _stores[name] = value;
	}

	public void Load(string name, string xml) => _stores[name] = new("store", XElement.Parse(xml));

	public string Read(string name) => string.Concat(_stores[name].Elements().Select(static element => element.ToString(SaveOptions.DisableFormatting)));

	/// <summary>Sections 8.3 and 8.7: candidate and startup exist only with their capability.</summary>
	public static bool Exists(NetConfLoopbackServer server, string name) => name switch
	{
		"running" => true,
		"candidate" => server.Has("candidate:1.0"),
		"startup" => server.Has("startup:1.0"),
		_ => false,
	};

	/// <summary>Section 8.3.5.2: what was not committed goes with the lock of the candidate.</summary>
	public void LockReleased(string name)
	{
		if (name == "candidate")
		{
			_stores["candidate"] = new(_stores["running"]);
		}
	}

	public XElement[] Get(NetConfLoopbackServer server, XElement operation) =>
		Filtered(server, operation, _stores["running"].Elements().Concat(_stores["state"].Elements()));

	public XElement[] GetConfig(NetConfLoopbackServer server, XElement operation) =>
		Choice(operation, "source") is { } source && Exists(server, source)
			? Filtered(server, operation, _stores[source].Elements())
			: [Error("invalid-value")];

	public XElement[] Copy(NetConfLoopbackServer server, uint session, XElement operation)
	{
		XElement? from = operation.Element(Base + "source")?.Elements().FirstOrDefault();
		if (Choice(operation, "target") is not { } target || !Exists(server, target) || from is null)
		{
			return [Error("invalid-value")];
		}

		bool inline = from.Name.LocalName == "config";
		if (!inline && (!Exists(server, from.Name.LocalName) || from.Name.LocalName == target))
		{
			return [Error("invalid-value")];
		}

		if (server.Locks.HeldByAnother(target, session))
		{
			return [Error("in-use")];
		}

		_stores[target] = new("store", (inline ? from : _stores[from.Name.LocalName]).Elements());
		return [Ok()];
	}

	public XElement[] Delete(NetConfLoopbackServer server, uint session, XElement operation)
	{
		// Section 7.4: the model of the operation offers startup and, not modelled here, url.
		if (Choice(operation, "target") is not ("startup" and { } target) || !Exists(server, target))
		{
			return [Error("invalid-value")];
		}

		if (server.Locks.HeldByAnother(target, session))
		{
			return [Error("in-use")];
		}

		_stores[target] = new("store");
		return [Ok()];
	}

	private static XElement[] Filtered(NetConfLoopbackServer server, XElement operation, IEnumerable<XElement> elements)
	{
		XElement root = new("store", elements);
		if (operation.Element(Base + "filter") is not { } filter)
		{
			return [new XElement(Base + "data", root.Elements())];
		}

		(XElement[]? selected, string? error) = NetConfServerFilter.Apply(server, filter, root);
		return selected is null ? [Error(error!)] : [new XElement(Base + "data", selected)];
	}
}
