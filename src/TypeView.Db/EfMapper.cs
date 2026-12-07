using Ef = EFViz;

namespace TypeView.Db;

/// <summary>
/// Converts the EFViz scan result (DbContexts, migrations, diffs) into the shared
/// diagram model, so the same viewer draws tables the way it draws C# types.
/// </summary>
public static class EfMapper
{
    public static DiagramData Map(Ef.DiagramData ef) =>
        new("TypeView.Db", ef.GeneratedAt, ef.Root, [], [], ef.Warnings, ef.Contexts.Select(MapContext).ToList());

    private static DbContextView MapContext(Ef.ContextResult c)
    {
        var steps = new List<Step>();
        Ef.Model? prev = null;
        foreach (var m in c.Migrations)
        {
            steps.Add(MapStep(c.Name, m.Id, m.Name, m.Timestamp, "migration", m.Model, prev, m.Diff));
            prev = m.Model;
        }
        if (c.PendingChanges is not null && c.CurrentModel is not null)
            steps.Add(MapStep(c.Name, "(snapshot)", "Pending model changes", null, "pending", c.CurrentModel, prev, c.PendingChanges));
        if (steps.Count == 0 && c.CurrentModel is not null)
        {
            var label = c.ModelSource == "source" ? "Current model (from source)" : "Current model";
            steps.Add(MapStep(c.Name, "(current)", label, null, "current", c.CurrentModel, null, null));
        }
        return new DbContextView(c.Name, c.Provider, c.ModelSource, steps);
    }

    private static Step MapStep(string context, string id, string label, string? timestamp, string kind, Ef.Model model, Ef.Model? prev, Ef.Diff? diff)
    {
        var added = diff?.AddedEntities.ToHashSet() ?? [];
        var modified = diff?.ModifiedEntities.ToDictionary(m => m.EntityFullName) ?? [];

        var types = model.Entities.Select(e =>
        {
            var change = added.Contains(e.FullName) ? "added" : modified.ContainsKey(e.FullName) ? "modified" : null;
            var members = e.Columns.Select(col => MapColumn(col, ColumnChange(col, modified.GetValueOrDefault(e.FullName)))).ToList();
            if (prev is not null && modified.TryGetValue(e.FullName, out var mod))
            {
                var before = prev.Entities.FirstOrDefault(p => p.FullName == e.FullName);
                foreach (var removed in mod.RemovedColumns)
                {
                    var col = before?.Columns.FirstOrDefault(c => c.Name == removed) ?? new Ef.Column { Name = removed, ColumnName = removed };
                    members.Add(MapColumn(col, "removed"));
                }
            }
            return MapEntity(e, context, members, change);
        }).ToList();

        if (prev is not null && diff is not null)
        {
            foreach (var name in diff.RemovedEntities)
            {
                var e = prev.Entities.FirstOrDefault(p => p.FullName == name);
                if (e is not null) types.Add(MapEntity(e, context, e.Columns.Select(c => MapColumn(c, null)).ToList(), "removed"));
            }
        }

        var addedRels = (diff?.AddedRelationships ?? []).Select(r => RelKey(r.Type, r.Dependent, r.Principal, r.ForeignKey, r.Via)).ToHashSet();
        var links = model.Relationships
            .Select(r => MapRelationship(r, model, addedRels.Contains(Key(r)) ? "added" : null))
            .ToList();
        if (prev is not null && diff is not null)
        {
            var removedRels = diff.RemovedRelationships.Select(r => RelKey(r.Type, r.Dependent, r.Principal, r.ForeignKey, r.Via)).ToHashSet();
            links.AddRange(prev.Relationships.Where(r => removedRels.Contains(Key(r))).Select(r => MapRelationship(r, prev, "removed")));
        }

        return new Step(id, label, timestamp, kind, types, links, diff?.ChangeCount ?? 0);
    }

    private static string? ColumnChange(Ef.Column col, Ef.ModifiedEntity? mod)
    {
        if (mod is null) return null;
        if (mod.AddedColumns.Contains(col.Name)) return "added";
        return mod.ModifiedColumns.Any(m => m.ColumnName == col.Name) ? "modified" : null;
    }

    private static TypeNode MapEntity(Ef.Entity e, string context, List<Member> members, string? change)
    {
        var kind = e.IsView ? "view" : e.IsJoinTable == true ? "join" : e.IsOwned == true ? "owned" : "table";
        var table = e.Table is null ? e.FullName : e.Schema is null ? e.Table : $"{e.Schema}.{e.Table}";
        var bases = e.BaseType is null ? new List<string>() : [Short(e.BaseType)];
        return new TypeNode(e.FullName, e.Name, e.Schema ?? "(default schema)", context, kind, bases, members, null, false, table, change);
    }

    private static Member MapColumn(Ef.Column col, string? change)
    {
        var type = col.StoreType ?? col.ClrType ?? "";
        if (!col.IsRequired && !type.EndsWith('?') && !type.Contains("nullable", StringComparison.OrdinalIgnoreCase)) type += "?";
        return new Member(col.ColumnName.Length > 0 ? col.ColumnName : col.Name, type, false, !col.IsRequired,
            col.IsPrimaryKey == true, col.IsForeignKey == true, change, col.Comment);
    }

    private static Link MapRelationship(Ef.Relationship r, Ef.Model model, string? change)
    {
        var kind = r.Type switch
        {
            "inheritance" => "inherits",
            "many-to-many" => "manyToMany",
            "one-to-one" => r.IsOwnership == true ? "owned" : "oneToOne",
            _ => r.IsOwnership == true ? "owned" : "manyToOne",
        };
        string? member;
        if (r.Type == "many-to-many")
        {
            member = r.Via is null ? null : "via " + Short(r.Via);
        }
        else
        {
            // Anchor the line on the FK column row: EF lists property names, rows show column names.
            var fk = r.ForeignKey.FirstOrDefault();
            var dependent = model.Entities.FirstOrDefault(e => e.FullName == r.Dependent);
            var column = dependent?.Columns.FirstOrDefault(c => c.Name == fk);
            member = column is null ? fk : column.ColumnName.Length > 0 ? column.ColumnName : column.Name;
        }
        return new Link(r.Dependent, r.Principal, kind, member, r.IsRequired, change);
    }

    private static string Key(Ef.Relationship r) => RelKey(r.Type, r.Dependent, r.Principal, r.ForeignKey, r.Via);

    // Same identity as EFViz's viewer uses to match relationships across migrations.
    private static string RelKey(string type, string dependent, string principal, List<string>? fk, string? via) =>
        $"{type}|{dependent}|{principal}|{string.Join(',', fk ?? [])}|{via ?? ""}";

    private static string Short(string fullName) => fullName[(fullName.LastIndexOf('.') + 1)..];
}
