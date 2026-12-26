# Teleports

`Game.World.EntityTeleporter` is the one teleport path (gameplay, Admin Mode's "Teleport here"). It
refuses anything but a free cell of the loaded map, builds a skeleton first, drops the movement destination, cancels a windup, and records the move
through `SpawnMoves` so it is safe between frames, mid-frame or from Presentation.

Cost of the teleport frame, measured with a probe (Release, straight shift): ~10 ms of Local square
walks (the promote walk 4.3-4.7 ms, 1.2-1.4 ms of it skeleton builds; the demote walk 5.2-6.4 ms),
since a teleport walks both full squares where a step walks only their edges. The first window shift
of a session adds ~20 ms of JIT compilation in the streamer's shift handler; later ones cost
0.3-0.5 ms. Hiding the ~9.5 s thaw of a Borough destination is the "Teleport countdown with a window
anchor" TODO.
