// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Apps.Cli.Database;

/// <summary>
/// Describes the objects of a database from <c>pg_catalog</c> as one line of text each, by names and definitions and never by
/// object ids, so that the lines of two databases can be compared. No table data is read.
/// </summary>
internal static class CatalogSnapshot
{
	// Access lists are sorted, and an absent one is written as the default that it stands for.
	// Column options whose names start with pg_ are the server's own bookkeeping, which differs from one database to the next.
	private const string SQL = """
		WITH s AS (
			SELECT oid, nspname, nspowner, nspacl FROM pg_namespace WHERE nspname !~ '^pg_' AND nspname <> 'information_schema'
		),
		c AS (
			SELECT pg_class.*, s.nspname || '.' || pg_class.relname AS name FROM pg_class JOIN s ON s.oid = relnamespace
		)
		SELECT concat_ws(' | ', 'schema', nspname, pg_get_userbyid(nspowner),
			(SELECT string_agg(a::text, ',' ORDER BY a::text) FROM unnest(COALESCE(nspacl, acldefault('n', nspowner))) a))
		FROM s
		UNION ALL
		SELECT concat_ws(' | ', 'relation', name, relkind::text, pg_get_userbyid(relowner),
			(SELECT string_agg(a::text, ',' ORDER BY a::text)
				FROM unnest(COALESCE(relacl, acldefault(CASE relkind WHEN 'S' THEN 's'::"char" ELSE 'r'::"char" END, relowner))) a),
			relpersistence::text, relrowsecurity::text, relforcerowsecurity::text, reloptions::text, 'replica=' || relreplident::text,
			(SELECT concat_ws(' ', 'valid=' || indisvalid, 'ready=' || indisready, 'identity=' || indisreplident, 'clustered=' || indisclustered)
				FROM pg_index WHERE indexrelid = c.oid),
			CASE WHEN relkind IN ('v', 'm') THEN pg_get_viewdef(c.oid) END,
			CASE WHEN relkind IN ('i', 'I') THEN pg_get_indexdef(c.oid) END,
			CASE WHEN relkind = 'p' THEN pg_get_partkeydef(c.oid) END,
			pg_get_expr(relpartbound, c.oid))
		FROM c
		UNION ALL
		SELECT concat_ws(' | ', 'column', c.name,
			(row_number() OVER (PARTITION BY c.oid ORDER BY a.attnum))::text, a.attname, format_type(a.atttypid, a.atttypmod),
			a.attnotnull::text, a.attidentity::text, a.attgenerated::text,
			(SELECT collname FROM pg_collation WHERE oid = a.attcollation),
			pg_get_expr(d.adbin, d.adrelid), 'storage=' || a.attstorage::text, 'compression=' || a.attcompression::text,
			'target=' || COALESCE(a.attstattarget, -1)::text, (SELECT string_agg(x, ',' ORDER BY x) FROM unnest(a.attoptions) x WHERE x NOT LIKE 'pg\_%'),
			(SELECT string_agg(x::text, ',' ORDER BY x::text) FROM unnest(a.attacl) x))
		FROM c
		JOIN pg_attribute a ON a.attrelid = c.oid AND a.attnum > 0 AND NOT a.attisdropped
		LEFT JOIN pg_attrdef d ON d.adrelid = c.oid AND d.adnum = a.attnum
		WHERE c.relkind IN ('r', 'p', 'v', 'm', 'f', 'c')
		UNION ALL
		SELECT concat_ws(' | ', 'constraint', s.nspname, (SELECT name FROM c WHERE c.oid = conrelid),
			(SELECT typname FROM pg_type WHERE oid = contypid), conname, pg_get_constraintdef(k.oid), convalidated::text)
		FROM pg_constraint k JOIN s ON s.oid = connamespace
		UNION ALL
		SELECT concat_ws(' | ', 'sequence', c.name, format_type(seqtypid, NULL), seqstart::text, seqincrement::text, seqmin::text,
			seqmax::text, seqcache::text, seqcycle::text)
		FROM pg_sequence JOIN c ON c.oid = seqrelid
		UNION ALL
		SELECT concat_ws(' | ', 'type', s.nspname, t.typname, t.typtype::text, pg_get_userbyid(t.typowner),
			(SELECT string_agg(a::text, ',' ORDER BY a::text) FROM unnest(COALESCE(t.typacl, acldefault('T', t.typowner))) a),
			(SELECT string_agg(enumlabel, ',' ORDER BY enumsortorder) FROM pg_enum WHERE enumtypid = t.oid),
			CASE WHEN t.typtype = 'd' THEN format_type(t.typbasetype, t.typtypmod) END, t.typnotnull::text, t.typdefault,
			(SELECT format_type(rngsubtype, NULL) FROM pg_range WHERE rngtypid = t.oid))
		FROM pg_type t JOIN s ON s.oid = t.typnamespace
		WHERE t.typelem = 0 AND (t.typrelid = 0 OR EXISTS (SELECT 1 FROM c WHERE c.oid = t.typrelid AND c.relkind = 'c'))
		UNION ALL
		SELECT concat_ws(' | ', 'routine', s.nspname, p.proname, pg_get_function_identity_arguments(p.oid), pg_get_userbyid(p.proowner),
			(SELECT string_agg(a::text, ',' ORDER BY a::text) FROM unnest(COALESCE(p.proacl, acldefault('f', p.proowner))) a),
			CASE WHEN p.prokind = 'a'
				THEN (SELECT concat_ws(' ', aggtransfn::text, aggfinalfn::text, agginitval) FROM pg_aggregate WHERE aggfnoid = p.oid)
				ELSE pg_get_functiondef(p.oid)
			END)
		FROM pg_proc p JOIN s ON s.oid = p.pronamespace
		UNION ALL
		SELECT concat_ws(' | ', 'trigger', c.name, tgname, tgenabled::text, pg_get_triggerdef(t.oid))
		FROM pg_trigger t JOIN c ON c.oid = t.tgrelid
		WHERE NOT t.tgisinternal
		UNION ALL
		SELECT concat_ws(' | ', 'policy', c.name, polname, polcmd::text, polpermissive::text,
			(SELECT string_agg(pg_get_userbyid(r), ',' ORDER BY pg_get_userbyid(r)) FROM unnest(polroles) r),
			pg_get_expr(polqual, polrelid), pg_get_expr(polwithcheck, polrelid))
		FROM pg_policy JOIN c ON c.oid = polrelid
		UNION ALL
		SELECT concat_ws(' | ', 'default access', pg_get_userbyid(defaclrole),
			(SELECT nspname FROM pg_namespace WHERE oid = defaclnamespace), defaclobjtype::text,
			(SELECT string_agg(a::text, ',' ORDER BY a::text) FROM unnest(defaclacl) a))
		FROM pg_default_acl
		UNION ALL
		SELECT concat_ws(' | ', 'extension', extname, extversion, (SELECT nspname FROM pg_namespace WHERE oid = extnamespace))
		FROM pg_extension
		UNION ALL
		SELECT concat_ws(' | ', 'comment', i.type, i.identity, d.description)
		FROM pg_description d CROSS JOIN LATERAL pg_identify_object(d.classoid, d.objoid, d.objsubid) i
		WHERE d.objoid >= 16384 OR d.objoid = (SELECT oid FROM pg_namespace WHERE nspname = 'public')
		UNION ALL
		SELECT concat_ws(' | ', 'statistics', s.nspname, x.stxname, pg_get_userbyid(x.stxowner), pg_get_statisticsobjdef(x.oid),
			x.stxstattarget::text)
		FROM pg_statistic_ext x JOIN s ON s.oid = x.stxnamespace
		UNION ALL
		SELECT concat_ws(' | ', 'rule', c.name, r.rulename, r.ev_enabled::text, pg_get_ruledef(r.oid))
		FROM pg_rewrite r JOIN c ON c.oid = r.ev_class
		WHERE r.rulename <> '_RETURN'
		UNION ALL
		SELECT concat_ws(' | ', 'inherits', c.name, p.name, i.inhseqno::text)
		FROM pg_inherits i JOIN c ON c.oid = i.inhrelid JOIN c p ON p.oid = i.inhparent
		UNION ALL
		SELECT concat_ws(' | ', 'owned by', c.name, o.name, a.attname)
		FROM pg_depend d
		JOIN c ON c.oid = d.objid AND c.relkind = 'S'
		JOIN c o ON o.oid = d.refobjid
		JOIN pg_attribute a ON a.attrelid = o.oid AND a.attnum = d.refobjsubid
		WHERE d.classid = 'pg_class'::regclass AND d.refclassid = 'pg_class'::regclass AND d.deptype IN ('a', 'i')
		UNION ALL
		SELECT concat_ws(' | ', 'collation', s.nspname, l.collname, pg_get_userbyid(l.collowner),
			(to_jsonb(l) - '{oid,collname,collnamespace,collowner,collversion}'::text[])::text)
		FROM pg_collation l JOIN s ON s.oid = l.collnamespace
		""";

	/// <summary>
	/// Reads the lines of a database.
	/// </summary>
	/// <param name="database">The connection string of the database.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the lines in ordinal order.</returns>
	internal static async Task<IReadOnlyList<string>> ReadAsync(string database, CancellationToken cancellationToken)
	{
		NpgsqlConnection connection = new(database);
		await using (connection.ConfigureAwait(false))
		{
			await connection.OpenAsync(cancellationToken).ConfigureAwait(false);

			// With nothing on the search path, every name in a definition is written with its schema.
			NpgsqlCommand path = new("SET search_path = ''", connection);
			await using (path.ConfigureAwait(false))
			{
				await path.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
			}

			NpgsqlCommand command = new(SQL, connection);
			await using (command.ConfigureAwait(false))
			{
				NpgsqlDataReader reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
				await using (reader.ConfigureAwait(false))
				{
					List<string> lines = [];
					while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
					{
						lines.Add(reader.GetString(0).ReplaceLineEndings("\n"));
					}

					lines.Sort(StringComparer.Ordinal);

					return lines;
				}
			}
		}
	}
}
