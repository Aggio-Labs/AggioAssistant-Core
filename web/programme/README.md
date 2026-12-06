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
- **Stairs and elevators**: *+ Escalier* adds a square bubble that serves several floors (all, or those checked in its details), drawn at the same place on each of them: the rooms of any floor link to it, so going up and down is a room of the programme, never a link. Its area counts on each floor it serves.
- The programme is kept in the browser (`localStorage`) and saved or opened as a JSON file.

## With a plug-in

In WebView2 the page sends `{ type: "programme", programme }` to its host on every change (`chrome.webview.postMessage`) and loads what the host sends as `{ type: "load", programme }`. `window.programme` (`get`, `set`, `problems`, `totals`) is the same interface for the tests.
