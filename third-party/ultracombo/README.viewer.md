Source: https://github.com/thefixinhixon/UltraCombo (MIT, copyright 2026 thefixinhixon).

This source snapshot provides the MIPS interpreter, memory bus, raw IDE disk reader, DCS devices and game profiles for KI Viewer's headless arcade stage helper. The SDL frontend is not used. The original license accompanies the runtime.

Viewer changes: instruction and framebuffer-store observation hooks in cpu.c; a raw-only disk header in ide.c; silent sound-command handling in mem.c during scenery previews. The viewer runner in ../../native/arcade.c selects original stages, advances native scanline timing, records background and scenery passes and omits fighter/HUD rendering. It holds combatant state and omits unused DSP processing during silent scene playback. No game ROM or disk data is included in this source snapshot or modified by the runner.

Build with ../../tools/build_arcade.sh. Preparation states are private local generated inputs and depend on this state layout. The runtime opens extracted disk images read only; its settings overlay remains in memory.
