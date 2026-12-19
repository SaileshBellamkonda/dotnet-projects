// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Sap.GuiScripting.Testing.Internal;

/// <summary>
/// A mocked <c>GuiConnection</c>.
/// </summary>
internal sealed class MockConnection(MockApplication application, int number, string description) : MockComObject
{
	// SAP allows six sessions per connection by default.
	private const int MAX_SESSIONS = 6;

	private readonly List<MockSession> _sessions = [];
	private int _opened;

	internal string Id { get; } = string.Create(CultureInfo.InvariantCulture, $"/app/con[{number}]");

	internal MockApplication Application => application;

	internal IReadOnlyList<MockSession> Sessions => _sessions;

	internal MockSession OpenSession()
	{
		MockSession session = new(this, _opened++);
		_sessions.Add(session);
		return session;
	}

	internal void CreateSession(MockSession source)
	{
		if (_sessions.Count < MAX_SESSIONS)
		{
			OpenSession().SignIn(source.User, source.Client, source.Language);
		}
	}

	internal void CloseSession(MockSession session)
	{
		session.MarkClosed();
		_sessions.Remove(session);
		if (_sessions.Count == 0)
		{
			application.Remove(this);
		}
	}

	internal void Close()
	{
		foreach (MockSession session in _sessions)
		{
			session.MarkClosed();
		}

		_sessions.Clear();
		application.Remove(this);
	}

	internal override object? Get(string member, object?[] args) => member switch
	{
		"Description" => description,
		"DisabledByServer" => false,
		"Children" => new MockCollection([.. _sessions]),
		_ => base.Get(member, args),
	};

	internal override object? Call(string member, object?[] args)
	{
		switch (member)
		{
			case "CloseConnection":
				Close();
				return null;
			case "CloseSession":
				string id = Text(args[0]);
				if (_sessions.Find(session => session.Id == id) is { } closing)
				{
					CloseSession(closing);
				}

				return null;
			default:
				return base.Call(member, args);
		}
	}
}
