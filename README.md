# TypeView

Interactive class diagrams for C#, straight from the source code.

TypeView reads your `.cs` files with the Roslyn parser (no build, no project load)
and writes one self-contained `index.html` that opens offline in any browser.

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
- One color per kind of type: class, record, struct / record struct, enum, interface.
- One frame per namespace (can be turned off), each laid out on its own.

In the page: drag boxes, zoom with the wheel, pan by dragging the background, search
with `/`, filter by project and namespace, show or hide external types, and click a box
to fade everything but its own links and open its details.

To unclutter: compact all boxes to their header with the toolbar button, or double-click
one box to compact or expand just that one. Click a namespace title to collapse the whole
frame into one block (its links then point to the block), click the block to expand it,
and drag a title to move the frame. Box positions are kept in the browser. Export to SVG
or PNG.

## Limits

TypeView reads syntax only, without a semantic model. Types are matched by simple name
(same namespace first, then same project); an ambiguous name produces a warning. An
external base type is taken as an interface when its name follows the `IName` convention.

## Build and test

```
dotnet build TypeView.slnx
dotnet test --solution TypeView.slnx
dotnet run --project src/TypeView -- <folder | file.slnx> -o out
```

## Credits and license

TypeView is derived from [EFViz](https://github.com/thedigitaljedi86/EFViz)
by the EFViz contributors, released under the MIT License. The interactive viewer
(layout, pan and zoom, drag, search, details panel, themes, export) and the HTML
emitter are adapted from EFViz.

TypeView is released under the MIT License. See [LICENSE](LICENSE), which keeps the
original EFViz copyright and permission notice.
