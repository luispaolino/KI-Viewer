/* Read just the disk region containing palettes and fighter banks.
   Keep FILE ownership here so Windows paths never pass through an ANSI API. */
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <libchdr/chd.h>

__declspec(dllexport) int ki_chd_read(const wchar_t *path, unsigned char *out, uint32_t bytes)
{
    FILE *file = _wfopen(path, L"rb");
    if (!file) return 0;
    chd_file *disk = NULL;
    if (chd_open_file(file, CHD_OPEN_READ, NULL, &disk) == CHDERR_NONE) {
        const chd_header *header = chd_get_header(disk);
        uint32_t size = header->hunkbytes;
        if (size && size <= 512 * 1024 && bytes <= header->logicalbytes) {
            for (uint32_t i = 0; bytes; i++) {
                if (bytes < size) {
                    unsigned char *last = malloc(size);
                    if (last && chd_read(disk, i, last) == CHDERR_NONE) {
                        memcpy(out, last, bytes);
                        bytes = 0;
                    }
                    free(last);
                    break;
                }
                if (chd_read(disk, i, out) != CHDERR_NONE) break;
                out += size;
                bytes -= size;
            }
        }
        chd_close(disk);
    }
    fclose(file);
    return bytes == 0;
}
