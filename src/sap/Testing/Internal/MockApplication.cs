// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Sap.GuiScripting.Testing.Internal;

/// <summary>
/// The mocked <c>GuiApplication</c>.
/// </summary>
internal sealed class MockApplication(SapGuiMock mock) : MockComObject
{
	private readonly List<MockConnection> _connections = [];
	private int _opened;

	internal SapGuiMock Mock => mock;

	internal IReadOnlyList<MockConnection> Connections => _connections;

	internal void Remove(MockConnection connection) => _connections.Remove(connection);

	internal override object? Get(string member, object?[] args) => member switch
	{
		"MajorVersion" => (mock.Version.Major * 1000) + (mock.Version.Minor * 10),
		"ConnectionErrorText" => mock.ConnectionError ?? string.Empty,
		"Children" => new MockCollection([.. _connections]),
		"ActiveSession" => _connections.Count > 0 ? _connections[^1].Sessions[^1] : null,
		_ => base.Get(member, args),
	};

	internal override object? Call(string member, object?[] args)
	{
		if (member is not ("OpenConnection" or "OpenConnectionByConnectionString"))
		{
			return base.Call(member, args);
		}

		if (mock.ConnectionError is not null)
		{
			return null;
		}

		MockConnection connection = new(this, _opened++, Text(args[0]));
		_connections.Add(connection);
		MockSession session = connection.OpenSession();
		if (mock.SingleSignOnUser is { } user && !mock.IsOpeningSession)
		{
			session.SignInWithSingleSignOn(user);
		}
		else
		{
			session.ShowLogonScreen();
		}

		return connection;
	}
}
