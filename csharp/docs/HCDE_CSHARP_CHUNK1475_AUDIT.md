# Chunk 1475 hardware frame and savegame picture

Port commit `5a894a89dc6b0b866119ed3b2950e5bba08ad0c5`.

Four complete functions in `src/rendering/hwrenderer/hw_entrypoint.cpp`
cover 199 native lines. The port sets up main-view rendering, handles shader
timer rollover, updates canvases and camera textures before the main view,
and captures savegame pictures with screen blending and signed PNG pitch.
Save capture uses a separate viewpoint and restores the viewport and buffers
on encoder failure.

Four focused tests cover RGB and palette blending, flipped image rows,
save-buffer cleanup, interpolation restoration, shader timer rollover,
and software renderer dispatch. The host supplies the render device,
screen readback, and PNG writer. Live renderer and PNG encoder integration
remain unverified.

Port coverage and strict re-audit passed with zero hard failures and zero soft warnings. All 14 solution test projects passed.

Follow-up audit found that a viewport-restore failure could leave save buffers active. Buffer release now runs even when viewport restoration throws, with regression coverage for that cleanup path.
