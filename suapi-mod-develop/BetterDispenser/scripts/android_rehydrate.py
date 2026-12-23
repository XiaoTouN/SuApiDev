"""Reconstruct NativeAOT .hydrated data from the dehydrated stream in libSurvivalcraft.so (Android 2.5.10.3).
Source: dotnet/runtime release/11.0 StartupCodeHelpers.RehydrateData, DehydratedDataCommand, DehydratedDataNode."""
import struct

SO = r'D:\workspace\SuApiDev\tools\android-prepared\libSurvivalcraft.so'
BLOB = 0x20af003
HYDRATED_START = 0x3e11170
HYDRATED_END = 0x4601e48
OUT = r'D:\workspace\SuApiDev\suapi-mod-develop\BetterDispenser\logs\android_hydrated.bin'

def main():
    data = open(SO, 'rb').read()
    blob = BLOB
    dest0 = blob + struct.unpack_from('<i', data, blob)[0]
    assert dest0 == HYDRATED_START, hex(dest0)
    length = struct.unpack_from('<i', data, blob + 4)[0]
    p = blob + 8
    p_end = blob + length
    fixbase = p_end
    print(f'blob={blob:#x} dest={dest0:#x} length={length:#x} pEnd={p_end:#x}')

    def read_fixup(addr):
        return addr + struct.unpack_from('<i', data, addr)[0]

    out = bytearray(HYDRATED_END - HYDRATED_START)
    def write(addr, blob_bytes):
        off = addr - HYDRATED_START
        if off < 0 or off + len(blob_bytes) > len(out):
            raise ValueError(f'dest out of range {addr:#x}+{len(blob_bytes)}')
        out[off:off+len(blob_bytes)] = blob_bytes

    dest = dest0
    counts = {}
    while p < p_end:
        b = data[p]; p += 1
        cmd = b & 7
        payload = b >> 3
        extra = payload - 28
        if extra > 0:
            payload = 0
            for i in range(extra):
                payload |= data[p] << (8 * i); p += 1
            payload += 28
        counts[cmd] = counts.get(cmd, 0) + 1
        if cmd == 0:  # Copy
            write(dest, data[p:p+payload]); p += payload; dest += payload
        elif cmd == 1:  # ZeroFill
            if dest < HYDRATED_START or dest + payload > HYDRATED_END: raise ValueError('zerofill oob')
            dest += payload
        elif cmd == 2:  # RelPtr32Reloc
            target = read_fixup(fixbase + payload * 4)
            val = (target - dest) & 0xffffffff
            write(dest, struct.pack('<I', val)); dest += 4
        elif cmd == 3:  # PtrReloc
            target = read_fixup(fixbase + payload * 4)
            write(dest, struct.pack('<Q', target)); dest += 8
        elif cmd == 4:  # InlineRelPtr32Reloc
            for _ in range(payload):
                target = read_fixup(p)
                val = (target - dest) & 0xffffffff
                write(dest, struct.pack('<I', val)); p += 4; dest += 4
        elif cmd == 5:  # InlinePtrReloc
            for _ in range(payload):
                target = read_fixup(p)
                write(dest, struct.pack('<Q', target)); p += 4; dest += 8
        else:
            raise ValueError(f'bad command {cmd} at {p-1:#x}')
    assert p == p_end, (hex(p), hex(p_end))
    print('commands', counts, 'final dest', hex(dest), 'hydrated end', hex(HYDRATED_END))
    open(OUT, 'wb').write(out)
    print('wrote', OUT, len(out))

if __name__ == '__main__':
    main()
