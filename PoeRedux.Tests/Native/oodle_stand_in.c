// Stands in for oo2core on macOS and Linux, where the tests have no Oodle. "Compressed" data is the input with
// every bit flipped, so code that mixes up compressed and plain bytes still fails. The signatures are the ones
// LibBundle3 2.7.5 imports.
#include <stdint.h>

static intptr_t flip(const uint8_t *in, intptr_t size, uint8_t *out)
{
    for (intptr_t i = 0; i < size; i++)
        out[i] = (uint8_t)~in[i];
    return size;
}

intptr_t OodleLZ_Compress(int compressor, const uint8_t *in, intptr_t size, uint8_t *out, int level,
    const void *options, const void *dictionary, const void *matcher, void *scratch, intptr_t scratch_size)
{
    return flip(in, size, out);
}

intptr_t OodleLZ_Decompress(const uint8_t *in, intptr_t in_size, uint8_t *out, intptr_t out_size, int fuzz_safe,
    int check_crc, int verbosity, uint8_t *dictionary, intptr_t dictionary_size, void *callback, void *user_data,
    void *memory, intptr_t memory_size, int phase)
{
    return in_size == out_size ? flip(in, in_size, out) : 0;
}

intptr_t OodleLZ_GetCompressedBufferSizeNeeded(int compressor, intptr_t size) { return size + 64; }

intptr_t OodleLZ_GetCompressScratchMemBound(int compressor, int level, intptr_t size, const void *options) { return 64; }

int OodleLZDecoder_MemorySizeNeeded(int compressor, intptr_t size) { return 64; }
