# TypeView

Interactive class diagrams for C#, straight from the source code.

TypeView reads your `.cs` files with the Roslyn parser (no build, no project load)
and writes one self-contained `index.html` that opens offline in any browser.

Two tools share the same viewer, each writing its own page:

- `typeview`: C# types (classes, records, enums…) and how they relate.
- `typeview-db`: Entity Framework Core tables, from DbContexts, migrations and the model
  snapshot, with a timeline of migrations (the EFViz database view).

## Usage

```
typeview <folder | file.slnx> -o <output>
```

- `<folder>`: every `.csproj` under it is a project; a folder with no `.csproj` is read as one project.
- `<file.slnx>`: the projects listed in the solution.
- `-o <output>`: an output folder (gets `index.html`) or an `.html` file. Default: `typeview/index.html`.

Example:

```
typeview src/Projects/Sidi.Projects.Domain -o out/projects-domain
```

## What the diagram shows

- One box per class, record, record struct, struct, interface and enum, with its
  public properties, record parameters or enum values, its base type and interfaces.
- Lines for inheritance, interface implementation, composition (a property of a type)
  and collections (`List<T>`, `IReadOnlyList<T>`, arrays, dictionaries…).
- Typed-id links, dashed: a property of type `PersonId` links to `Person` when a type
  named `Person` exists. The `PersonId` struct itself is then not drawn.
- External types (from .NET or referenced libraries, such as `DateOnly` or `Result`)
  as dashed ghost boxes, hidden by default. C# keywords (`string`, `int`, `decimal`…)
  never become boxes.
- XML doc comments: the `/// <summary>` of types, properties and enum values, and the
  `<param>` of record parameters, shown in the details panel and as a hover hint on the
  box and on each row. In `typeview-db`, column comments (`HasComment`) show the same way.
- One color per kind of type: class, record, struct / record struct, enum, interface.
- Nested namespace frames (can be turned off): every level of the name is a frame inside
  its parent, so `Shop.Domain.Orders` sits in `Shop.Domain`, inside `Shop`. Each frame is
  laid out on its own and titled with its last segment.
- Top-down by inheritance: a base type or interface sits above the types that derive from
  it, like parent and child. Other links only order the boxes within a row; a long row wraps.

In the page: drag boxes, zoom with the wheel, pan by dragging the background, search
with `/`, filter by project and namespace, show or hide external types, and click a box
to fade everything but its own links and open its details. The details panel lists the
type's members in sections that open and close on a click (and stay that way): properties,
fields, constructors, methods with their signatures, and events, each with its modifiers
(`private`, `static`…) and doc summary. The box itself keeps only the public properties.

To unclutter: compact all boxes to their header with the toolbar button, or use the
▾/▸ button on a box (or double-click it) to compact or expand just that one. Click a namespace title to collapse the whole
frame, with the frames inside it, into one block (its links then point to the block); click
the block to expand it, and drag a title to move the frame with everything inside it. A box or frame being dragged stops before it would
overlap another one, and slides along the free axis. Box positions are kept in the browser;
when they would leave boxes on top of each other (on opening the page, or after a box is
expanded) the layout is redone automatically. Export to SVG
or PNG.

## Database view: typeview-db

```
typeview-db <folder | file.slnx> -o <output> [-c <DbContext>]
```

- Finds every `DbContext` under the folder (a `.slnx` is read through its folder), with its
  migrations and model snapshot, or its `OnModelCreating` and entity classes when there are none.
- `-c <DbContext>`: only that context. Default output: `typeview-db/index.html`.

The page shows one box per table, view, join table or owned type, colored by kind, with
columns, primary keys and foreign keys, grouped by schema. Lines are drawn for
many-to-one, one-to-one, many-to-many (via the join table) and owned types. A timeline at
the bottom steps through the migrations (arrow keys, space to play), and marks what each
one added, modified or removed. Join tables can be hidden.

## Limits

TypeView reads syntax only, without a semantic model. Types are matched by simple name
(same namespace first, then same project); an ambiguous name produces a warning. An
external base type is taken as an interface when its name follows the `IName` convention.

## Build and test

```
dotnet build TypeView.slnx
dotnet test --solution TypeView.slnx
dotnet run --project src/TypeView -- <folder | file.slnx> -o out
dotnet run --project src/TypeView.Db -- <folder | file.slnx> -o out-db
```

## Credits and license

TypeView is derived from [EFViz](https://github.com/thedigitaljedi86/EFViz)
by the EFViz contributors, released under the MIT License. The interactive viewer
(layout, pan and zoom, drag, search, details panel, themes, export) and the HTML
emitter are adapted from EFViz, and `typeview-db` includes the EFViz EF Core parser
(`src/TypeView.Db`) and its tests and example projects (`tests/TypeView.Tests`).

TypeView is released under the MIT License. See [LICENSE](LICENSE), which keeps the
original EFViz copyright and permission notice.
