#pragma once
#include <3ds.h>

// CPU screens, camera preview and GPU display transfers share 16-bit LCDs.
#define LINK_LCD_FORMAT GSP_RGB565_OES
#define LINK_TRANSFER_FLAGS (GX_TRANSFER_FLIP_VERT(0) | GX_TRANSFER_OUT_TILED(0) | \
    GX_TRANSFER_RAW_COPY(0) | GX_TRANSFER_IN_FORMAT(GX_TRANSFER_FMT_RGBA8) | \
    GX_TRANSFER_OUT_FORMAT(GX_TRANSFER_FMT_RGB565) | GX_TRANSFER_SCALING(GX_TRANSFER_SCALE_NO))

_Static_assert(sizeof(u16)==2,"CPU framebuffer writes require 16-bit pixels");
_Static_assert(((LINK_TRANSFER_FLAGS>>12)&15)==GX_TRANSFER_FMT_RGB565,
    "GPU output must match the RGB565 LCD framebuffer");
