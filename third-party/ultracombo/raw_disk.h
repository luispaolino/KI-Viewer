// The viewer opens extracted raw disks only. CHD extraction belongs to preparation.
#pragma once
#include <stdint.h>
typedef void chd_file;
typedef int chd_error;
typedef struct { uint64_t logicalbytes; uint32_t hunkbytes; uint8_t sha1[20]; } chd_header;
#define CHD_OPEN_READ 1
#define CHDERR_NONE 0
static int chd_open(const char *p, int mode, void *parent, void *out) { return 1; }
static int chd_read(void *disk, uint32_t block, void *out) { return 1; }
static const char *chd_error_string(int error) { return "Extract the CHD to a raw disk before viewing."; }
static const chd_header *chd_get_header(void *disk) { return 0; }
