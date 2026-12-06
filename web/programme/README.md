# Programme editor (bubble diagram) - prototype

The architectural programme of a building, drawn as a bubble diagram: each room a bubble (area, zone, requirements), each pair of rooms a link (required, wanted, indirect, avoid). The same file feeds the editor, the tools of the Assistant, the schematic plan it draws and the room data sheets.

**Status: prototype.** Open `index.html` in a browser: no build, no dependency, no server. Later the same page is shown in the palette of each plug-in (WebView2).

| File | What it holds |
|---|---|
| `index.html` | The editor: diagram, adjacency matrix, areas, room data sheets, JSON import and export |
| `programme.schema.json` | The format `aggioassistant.programme/1` (JSON Schema), SI units |
| `exemple-maison.json` | A sample house, also held inline by the editor (the tests check they match) |

## The editor

- **Diagram**: bubble size follows the area, colour the zone, the line the relation (double = required, single = wanted, dashed = indirect or visual, zigzag = avoid). The street and the north are drawn; *Disposer* places the bubbles from their links and their privacy (public toward the street).
- **Matrice**: the triangular adjacency matrix; a click on a cell cycles its relation.
- **Superficies**: net area per zone, gross factor, gross area, exterior spaces apart.
- **Fiches-locaux**: one sheet per room (requirements, relations), printable.
- **Gestures**: a long press on a room (mouse, finger or pen) draws a link from it at once, of the last type used; a click on a link picks its type, which becomes the default, and its nature (door, opening, visual, acoustic), drawn as a plan symbol in the middle of the line. A double-click, a double tap or a right-click on a room opens its details, with Supprimer (undone with Annuler or Ctrl+Z). Two fingers zoom, a double tap adds a room; the details open in a floating window, moved by its title. The project, its zones and its checks are a tab of their own (*Projet*); the file commands are under *Fichier*, the tools of the diagram show only on its tab.
- **Floors**: the tabs above the diagram show one floor at a time, or *Tous*; *+ Étage* adds one, and the *Projet* tab renames them, sets their elevation or removes an empty one. Each room is on one floor; the areas are given per floor too.
- **Type of project and templates**: the *Projet* tab chooses the type (single-family, multiplex, apartment tower) and starts the programme from one of its templates (a bungalow with basement, a two-storey cottage, a triplex, a sixplex, a 10-storey tower, a 16-storey mixed-use tower), also offered by *Fichier > Nouveau*. The type sets the zones of a new programme, the rooms *+ Piece* offers (dwellings 3½ to 5½, halls, exit stairs and elevators for a tower) and the *Logement* option of a room, counted in the areas. Each type is one entry of `PROJECT_TYPES`, its templates entries of `TEMPLATES`: industrial, commercial or institutional types come as more entries. Template names are given in English and French.
- **Site**: address, lot, zoning, frontage and depth, setbacks, height and storeys, coverage, floor area ratio, green space, parking per dwelling. The tab shows the buildable envelope and the largest footprint and floor area, and the checks compare the programme to them. The format already holds the outline of the lot and its documents (survey plan, zoning extract), for the assistant to read later.
- A level can stand for several identical floors (*×9*, the typical floors of a tower): its rooms count once per floor.
- **Stairs and elevators**: *+ Escalier* adds a square bubble that serves several floors (all, or those checked in its details), drawn at the same place on each of them: the rooms of any floor link to it, so going up and down is a room of the programme, never a link. Its area counts on each floor it serves.
- **Plan**: a schematic plan computed from the diagram, without AI, to see the size of the building and how its rooms meet. Each floor is a rectangle of its gross area, shaped by the buildable envelope of the site; stairs and elevators form a core at the same place on every floor; the rest is cut into one rectangle per room (slicing) in the order of the bubbles, the public side and the entrance on the street. Of several cuts, the one that keeps the most links is kept (*liens obligatoires respectés : 7 sur 8*); *Autre variante* gives the next. Doors and openings follow the links, the entrance opens on the street. *Forme* picks the parti: a bar, an L, a T, a U, a court, an exploded plan of wings around a pivot hall, or a fluid plan (an organic outline from the bubbles, cut into curved rooms of the right area); *Auto* chooses it from *Créativité*, which also spreads the wings, opens the U and frees the fluid outline. Stairs and elevators stay at the same place on every floor in every form, each floor reaching them; a stair out of line or without access is listed under the plan (*À revoir*). *Enregistrer le plan* keeps it in the programme (`plans`, metres), for a report and for AutoCAD; *SVG* and *DXF* export it (closed polylines on a layer per zone, doors and names on their own layers).
- The programme is kept in the browser (`localStorage`) and saved or opened as a JSON file.

## With a plug-in

In WebView2 the page sends `{ type: "programme", programme }` to its host on every change (`chrome.webview.postMessage`) and loads what the host sends as `{ type: "load", programme }`. `window.programme` (`get`, `set`, `problems`, `totals`) is the same interface for the tests.
