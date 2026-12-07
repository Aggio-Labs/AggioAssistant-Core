# Bubble Diagram (web/programme)

The bubble diagram tool of Aggio Labs (*Organigramme à bulles*): one file, `index.html`, no dependencies. Read `README.md` first: it describes every feature. This file holds the **rules Samuel set** for the tool, so they are never asked again nor broken by a later change. When he sets a new rule, add it here, in its section, in the same change.

## How to work

- **Generic rules only.** A plan problem is fixed by a rule that works for every project, never by a patch for one template or one plan. The goal is plans that work as often as possible.
- After a change to the plan, run every template in every form (bar, L, T, U, court, split, fluid) at creativity 0 and 60, and compare the problems listed with the run before: no new error, no new flaw.
- English first in code, identifiers and docs; the interface in French and English (`APP_TITLE`: *Aggio Labs - Organigramme à bulles* / *Bubble Diagram*).
- The UI stays as simple, dynamic and intuitive as possible: the drawing as large as possible, floating draggable windows (no docked panels), gestures (long press draws a link of the last type, tap a link to change its type, double-click or right-click opens a bubble's window).

## The plan comes from the diagram

- **The plan is generated strictly from the diagram.** If the diagram is wrong, the plan is wrong. Never add an element to the plan to make it compliant; fix the rule at the diagram level instead (the circulation rule, the models).
- No hall, corridor or room in the plan that the diagram does not have. A space left over joins a room beside it.
- **The plan need not be a rectangle.** A room's area moves only within its tolerance (±5 % wet and technical rooms, ±10 % most rooms and dwellings, ±15 % storage, parking, commercial; editable per room) to fit the shape. What no room can take within its tolerance is left out and shown hatched light grey as *Espace disponible*.
- **Floors need not match.** Only stairs, elevators and shafts must stack. An upper floor is generally no larger than the one below (small cantilevers tolerated, larger ones listed); the outline of the floor below shows in light grey, and the space a floor leaves under the floor above is hatched light grey (available to fill).
- In towers, bathrooms and kitchens of stacked dwellings stack as much as possible (plumbing): the dwelling detail puts them on the corridor wall, and the typical floors are one plan.
- **Passages and corridors in the plan are always the minimum** that joins the rooms, never the diagram's `grossFactor` estimate (that stays for the diagram's areas). No superfluous passage.
- Circulation is a bubble without area (`circulation: true`). A floor with three rooms or more reached on their own, or **two dwellings or more**, gets a corridor bubble linked to them, to the stairs and to the entrance. A hall is never the room that reaches several dwellings.
- Stairs and elevators are bubbles (`vertical`) on every floor they serve, never a link between floors. Their shafts have fixed dimensions (`SHAFTS`, `project.shafts`).

## Hard constraints

- **Minimum dimensions are hard constraints**, never only a warning: a room is grown and the plan made again. The rooms grown are named on the info line.
- **The plan never crosses the lot line, nor the setbacks** when they are applied (a parking below ground may use the whole lot). A form that does not fit falls back to the nearest form that does; when none fits, the adjustable rooms shrink in proportion (never the stairs, elevators, circulation, outdoor spaces, mechanical, electrical, garbage chute or waste room), a tenth at most per step, and a note names each room reduced.
- **Every dwelling has a door** on the corridor, a landing or the hall. A dwelling without access is never an acceptable plan: it is avoided first and listed.
- **A dwelling door never opens directly on a common stair**: always a landing or a corridor between them (a floor with one dwelling and a stair gets a *Palier*).
- Bedrooms, living rooms and dwellings always touch an exterior wall (1.8 m at least).
- A room linked to an outdoor space (balcony, terrace) touches the facade. Balconies belong to the dwelling models and are drawn on the plan.

## Stairs, elevators and corridors

- Exit stairs stand at opposite ends (NBC 3.4.2.3 distance checked).
- A corridor is continuous and never passes through a stair: stairs stand beside it, aligned with the core.
- Stairs and elevators closer than 4 m form one block, walls aligned, no strip between them.
- No exterior door from a common corridor on the upper floors.
- The entrance of a house or of the building always has a door to the outside (1 m of exterior wall at least, it runs from the corridor to the facade); a dwelling's entrance opens on the common corridor.
- Service rooms (garbage chute, waste room...) have their minimum dimensions and a door.

## Forms and variants

- Creativity is not a live slider and not a mere deformation: it sets how much latitude *Autre variante* takes in the shape. It keeps the plan functional: no detached pavilion, no passage between blocks, no wing turned on its own; wings stay joined to the hub, blocks deformed to join without gaps. No stepped or arc ("pointe de tarte") facades.
- In creative shapes only the exterior walls bend; the interior walls stay on roughly straight axes and need not follow the facade.
- *Satisfaction* sets what *Autre variante* changes: below a third the shape within the chosen form (never another form), to two thirds the arrangement of the rooms, above that two rooms swapped. *Autre variante* always changes the image.

- An opening (*Ouverture*) leaves no wall at all between its two rooms: the whole wall they share is a white gap, no line, no jambs (plan and diagram symbol).

## Room types and default connections

- Every room has a type (*Type de pièce* in its window, else from its name): common area (living, dining, kitchen, entrance), circulation area (passage, corridor, hall), private area (bedroom, bathroom), technical area (laundry, storage, mechanical).
- A passage or corridor is drawn only to reach closed rooms (private, technical, dwellings): common rooms open on each other need none.
- A private or technical room touching a circulation always has a door to it, whatever its link says (only a link to avoid keeps it closed).
- The entrance always opens on the street, as the garage: its door on the street facade, nothing built in front of it (an exploded plan turns its wing toward the street; a core of common stairs against the street leaves the hall in front of it).
- The type sets the connection when the diagram gives none (no link, or a link of no kind): common and circulation areas touching each other never have a wall between them (an opening), unless the link asks for a door; a private or technical room touching a circulation always has a door to it, even without a link.

## Garage and parking

- A garage has the functional size of its cars (r.cars, else its name, else its area): 1 car 3.7 x 6.1 m, 2 cars 6.1 x 6.1 m, 3 cars 9.2 x 6.7 m, 2.4 m clear height, door 2.7 / 4.9 / 7.6 m wide and 2.13 m high.
- A garage is reached from the street: beside the building or in front of it, its door on the street side, nothing built between it and the street, never at the back; within the setbacks like the building.
- The parking never shrinks to fit the lot (its places are counted); a floor whose rooms alone exceed the ground they may cover is reported as such (another level, or a smaller programme).

## Dwellings

- A dwelling's rooms are a **model**: a large bubble in the same diagram holding room bubbles and links, applied to dwellings by a long press (`unit.model`); one model gives the same arrangement in every dwelling it applies to. Templates come with one typical model per dwelling type (studio, 3½, 4½, 5½).
- The dwelling entrance (orange) is always the first room from the corridor, at the door, 1.5 m wide at least.
- Dwellings counted in one bubble are distinct on the plan (a wall between them, numbered *n°*).

## Direction

- Later: the tool moves to its own repository, independent of AggioAssistant, which only gets a button opening the web page. The report (*Rapport* tab, PDF and Markdown for an AI) is what an AI uses to draw the technical plan and the 3D model.
