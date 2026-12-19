// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json;

namespace GoldBull.Sap.GuiScripting.Testing.Internal;

/// <summary>
/// A mocked <c>GuiSession</c>: the screen it shows, the popups on top, the status bar and the logged-on user.
/// </summary>
internal sealed partial class MockSession : MockComObject
{
	private readonly List<SapGuiMockScreen> _popups = [];
	private readonly SapGuiMockElement _commandField = new("tbar[0]/okcd", SapGuiComponentType.OkCodeField);
	private readonly int _number;
	private SapGuiMockScreen _screen;
	private bool _closed;
	private string _transaction = string.Empty;

	internal MockSession(MockConnection connection, int number)
	{
		Connection = connection;
		_number = number;
		_screen = Mock.Home;
		Id = string.Create(CultureInfo.InvariantCulture, $"{connection.Id}/ses[{number}]");
	}

	internal MockConnection Connection { get; }

	internal string Id { get; }

	internal string User { get; private set; } = string.Empty;

	internal string Client { get; private set; } = string.Empty;

	internal string Language { get; private set; } = string.Empty;

	internal MockStatus Status { get; private set; } = MockStatus.None;

	internal SapGuiMockScreen ActiveScreen => _popups.Count > 0 ? _popups[^1] : _screen;

	private SapGuiMock Mock => Connection.Application.Mock;

	internal void MarkClosed() => _closed = true;

	internal void Record(SapGuiMockAction action) => Mock.Record(action);

	internal void ReportStatus(SapGuiMessageType type, string text, string messageId, string messageNumber) =>
		Status = new MockStatus(type, text, messageId, messageNumber);

	internal void Show(SapGuiMockScreen screen)
	{
		CloseMenu();
		if (screen.IsPopup)
		{
			_popups.Add(screen);
			return;
		}

		_popups.Clear();
		_screen = screen;
		_transaction = screen.TransactionCode ?? _transaction;
	}

	internal void ClosePopup()
	{
		if (_popups.Count > 0)
		{
			_popups.RemoveAt(_popups.Count - 1);
		}
	}

	internal bool ClosePopup(SapGuiMockScreen screen)
	{
		if (_popups.Count == 0 || _popups[^1] != screen)
		{
			return false;
		}

		ClosePopup();
		return true;
	}

	internal void ReportSystemMessage(string text)
	{
		SapGuiMockScreen popup = new("System message", isPopup: true) { Program = "SAPMSDYP", Message = text };
		popup.Button("tbar[0]/btn[0]", "Continue");
		Show(popup);
	}

	internal override object? Get(string member, object?[] args)
	{
		ThrowIfClosed();
		return member switch
		{
			"Id" => Id,
			"Busy" => false,
			"Parent" => Connection,
			"ActiveWindow" => new MockWindow(this, ActiveScreen, _popups.Count),
			"Info" => new MockValues(new()
			{
				["SystemName"] = Mock.SystemName,
				["Client"] = Client,
				["User"] = User,
				["Language"] = Language,
				["Transaction"] = _transaction,
				["Program"] = ActiveScreen.Program,
				["ScreenNumber"] = ActiveScreen.ScreenNumber,
				["SessionNumber"] = _number + 1,
			}),
			_ => base.Get(member, args),
		};
	}

	internal override object? Call(string member, object?[] args)
	{
		ThrowIfClosed();
		switch (member)
		{
			case "FindById":
				return Resolve(Text(args[0]));
			case "StartTransaction":
				StartTransaction(Text(args[0]));
				return null;
			case "EndTransaction":
				Status = MockStatus.None;
				Show(Mock.Home);
				return null;
			case "SendCommand":
				ExecuteCommand(Text(args[0]));
				return null;
			case "CreateSession":
				Connection.CreateSession(this);
				return null;
			case "GetObjectTree":
				return ObjectTree(Text(args[0]));
			default:
				return base.Call(member, args);
		}
	}

	internal MockComObject? Resolve(string id)
	{
		string path = MockIds.WithoutSession(id);
		int end = path.IndexOf(']', StringComparison.Ordinal);
		if (!path.StartsWith("wnd[", StringComparison.Ordinal) || end < 0
			|| !int.TryParse(path.AsSpan(4, end - 4), NumberStyles.None, CultureInfo.InvariantCulture, out int window) || window > _popups.Count)
		{
			return null;
		}

		SapGuiMockScreen screen = window == 0 ? _screen : _popups[window - 1];
		string relative = MockIds.Relative(path);
		if (relative.Length == 0)
		{
			return new MockWindow(this, screen, window);
		}

		if (window == 0 && relative == "sbar")
		{
			return new MockStatusBar(this);
		}

		SapGuiMockElement? element = screen.Find(relative) ?? (window == 0 && relative == _commandField.Id ? _commandField : null);
		return element is null ? null : new MockNode(this, screen, window, element);
	}

	private string ObjectTree(string id)
	{
		if (Mock.Version < new SapGuiVersion(8, 0))
		{
			throw new SapGuiException("SAP GUI call 'GetObjectTree' failed: this SAP GUI release has no such member.") { MemberName = "GetObjectTree" };
		}

		IEnumerable<string> children = ActiveScreen.Elements.Select(static element => $"\"{JsonEncodedText.Encode(element.Id)}\"");
		return $"{{\"id\":\"{JsonEncodedText.Encode(id)}\",\"children\":[{string.Join(',', children)}]}}";
	}

	private void ThrowIfClosed()
	{
		if (_closed)
		{
			throw new SapGuiException("The SAP GUI session is closed.");
		}
	}
}
