"""Leitor independente dos AAF do MM Central (so no desenvolvimento). O AAF e lido por este arquivo, em KLV; a midia, pelo pyaaf2 1.7.1.

Uso: python check_aaf.py pasta     (pasta criada por "MMCentral.Tests.exe checkin <ffmpeg> <pasta>")
Segue o master clip ate cada MXF e a fita, e confere que toda propriedade esta declarada para a classe do objeto."""
import os
import sys
from urllib.parse import unquote

from aaf2.mobid import MobID
from aaf2.mxf import MXFFile

LOCAL = bytes.fromhex('060e2b34025301010d010101')
STRONG = {0x4701, 0x4803, 0x3b03, 0x3b04, 0x4403, 0x1001, 0x1901, 0x2f01, 0x3b06, 0xfffc, 0xfff8}


def check(ok, what):
    if not ok:
        raise SystemExit('FALHOU: ' + what)


def n(b):
    return int.from_bytes(b, 'big')


def text(b):
    check(b[-2:] == b'\0\0', 'texto sem fim')
    return b[:-2].decode('utf-16-be')


class Aaf:
    def __init__(self, path):
        d, o = open(path, 'rb').read(), 0
        self.objects, self.primer, self.header = {}, {}, None
        while o < len(d):
            key, size = d[o:o + 16], n(d[o + 17:o + 25])
            v = d[o + 25:o + 25 + size]
            if key.hex() == '060e2b34020501010d01020101050100':
                check(n(v[4:8]) == 18 and len(v) == 8 + 18 * n(v[:4]), 'primer')
                self.primer = {n(v[i:i + 2]): v[i + 2:i + 18] for i in range(8, len(v), 18)}
            elif key.startswith(LOCAL):
                p, q = {}, 0
                while q < size:
                    size_of = n(v[q + 2:q + 4])
                    p[n(v[q:q + 2])] = v[q + 4:q + 4 + size_of]
                    q += 4 + size_of
                self.objects[p[0x3c0a]] = (key, p)
                if key[12:15] == b'\x01\x01\x2f':
                    self.header = p
            o += 25 + size
        check(o == len(d), 'fim do arquivo')
        self.definitions()

    def many(self, b):
        return [b[i:i + 16] for i in range(8, len(b), 16)]

    def definitions(self):
        """Cada classe com suas propriedades (0x0009), a classe acima (0x0008) e o identificador (0x0005)."""
        classes = {}
        for uid, (key, p) in self.objects.items():
            if key[12:14] == b'\x02\x01':
                name = p[0x0005]
                props = set()
                for x in self.many(p.get(0x0009, bytes(8))):
                    q = self.objects[x][1]
                    props.add(q[0x0005])
                classes[uid] = (name, p.get(0x0008), props)
        self.classes = {}
        for uid, (name, up, props) in classes.items():
            total = set(props)
            while up in classes and up != uid:
                total |= classes[up][2]
                if classes[up][1] == up:
                    break
                uid, up = up, classes[up][1]
            self.classes[name[12:16]] = total


def props_known(a, objects):
    for key, p in objects:
        for tag in p:
            check(tag in a.primer, 'propriedade %04x fora do primer' % tag)
            check(tag == 0x3c0a or a.primer[tag] in a.classes[key[12:16]], 'propriedade %04x em %s' % (tag, key[12:16].hex()))


def one(path, folder):
    a = Aaf(path)
    get = lambda uid: a.objects[uid][1]
    kind = lambda uid: a.objects[uid][0][14]
    slots = lambda mob: [get(x) for x in a.many(mob[0x4403])]
    clip = lambda slot: get(a.many(get(slot[0x4803])[0x1001])[0])
    mine, todo = [], [a.header[0x3c0a]]
    while todo:
        uid = todo.pop()
        key, p = a.objects[uid]
        mine.append((key, p))
        for tag, v in p.items():
            if tag in STRONG and tag != 0x3b04:
                todo += [v] if len(v) == 16 else a.many(v)
    props_known(a, mine)
    mobs = a.many(get(a.header[0x3b03])[0x1901])
    masters = [get(x) for x in mobs if kind(x) == 0x36]
    sources = {get(x)[0x4401]: get(x) for x in mobs if kind(x) == 0x37}
    check(len(masters) == 1, 'um master clip')
    master, tracks, tape = masters[0], [], None
    known = {p[0x1b01] for k, p in a.objects.values() if k[12:15] == b'\x01\x01\x1b'}
    for i, slot in enumerate(slots(master)):
        c = clip(slot)
        source = sources[c[0x1101]]
        only = slots(source)
        check(len(only) == 1 and only[0][0x4801] == c[0x1102] and n(slot[0x4801]) == i + 1, 'trilha do arquivo')
        e = clip(only[0])
        origin = sources[e[0x1101]]
        check(tape is None or tape is origin, 'uma fita')
        tape = origin
        end = clip([x for x in slots(origin) if x[0x4801] == e[0x1102]][0])
        check(end[0x1101] == bytes(32) and c[0x0201] == e[0x0201] == end[0x0201] and c[0x0201] in known, 'tipo da trilha')
        check(c[0x0202] == e[0x0202] and n(c[0x1201]) == n(e[0x1201]) == 0 and slot[0x4b01] == only[0][0x4b01], 'duracao')
        d = get(source[0x4701])
        url = text(get(a.many(d[0x2f01])[0])[0x4001])
        name = unquote(url).split('/')[-1]
        media = os.path.join(folder, name)
        check(url.startswith('file:') and os.path.isfile(media), 'arquivo da trilha ' + name)
        m = MXFFile(media)
        check(MobID(bytes_le=swap(source[0x4401])) in {p.mob_id for p in m.packages()}, 'identificador de ' + name)
        whole = open(media, 'rb').read(1 << 20)
        body = mxf_track(whole)
        check(body == (n(only[0][0x4801]), n(only[0][0x4804])), 'trilha dentro de %s: %s' % (name, body))
        if i == 0:
            same = descriptor(whole, 0x51)
            for tag in (0x3001, 0x3201, 0x3202, 0x3203, 0x3204, 0x3205, 0x3206, 0x3207, 0x3208, 0x3209, 0x320a, 0x320b, 0x320c, 0x320d, 0x320e, 0x3301, 0x3302, 0x3303, 0x3304, 0x3305, 0x3306, 0x3308):
                check(d[tag] == same[tag], 'descritor %04x de %s: %s, %s' % (tag, name, d[tag].hex(), same[tag].hex()))
            check(d[0xffdf] == same[0x8000] and n(d[0xffe0]) == n(same[0x8007]) and n(d[0xfff6]) == 4076 and d[0x3002] == c[0x0202], 'descritor MPEG de ' + name)
        else:
            same = descriptor(whole, 0x48)
            for tag in (0x3001, 0x3002, 0x3d01, 0x3d03, 0x3d07, 0x3d09, 0x3d0a):
                check(d[tag] == same[tag], 'descritor %04x de %s' % (tag, name))
        tracks.append(n(c[0x0202]))
    clock = [get(x[0x4803]) for x in slots(tape) if n(x[0x4801]) == 1][0]
    check(kind(clock[0x3c0a]) == 0x14 and n(clock[0x1502]) == 30, 'timecode')
    tags = {text(get(x)[0x5001]): get(x) for x in a.many(master[0xfffc])}
    length = get(a.many(tags['_EXPORT'][0xfff8])[0])[0x5003][17:].decode('utf-16-le').rstrip('\0')
    print('ok %s | %s | inicio %d%s | %s quadros (%s) | %d trilhas' % (os.path.basename(path), text(master[0x4402]), n(clock[0x1501]), ' DF' if clock[0x1503] == b'\1' else '', tracks[0], length, len(tracks)))


def swap(b):
    """O AAF comum guarda o fim do identificador como GUID do Windows."""
    return b[:16] + b[16:20][::-1] + b[20:22][::-1] + b[22:24][::-1] + b[24:]


def sets(d):
    o = 0
    while o + 17 < len(d):
        l, h = d[o + 16], 17
        if l & 0x80:
            h += l & 0x7f
            l = n(d[o + 17:o + h])
        if d[o:].startswith(LOCAL):
            p, q = {}, o + h
            while q < o + h + l:
                s = n(d[q + 2:q + 4])
                p[n(d[q:q + 2])] = d[q + 4:q + 4 + s]
                q += 4 + s
            yield d[o + 14], p
        o += h + l


def descriptor(d, kind):
    return [p for k, p in sets(d) if k == kind][0]


def mxf_track(d):
    return [(n(p[0x4801]), n(p[0x4804])) for k, p in sets(d) if k == 0x3b and n(p[0x4804])][0]


if __name__ == '__main__':
    sys.stdout.reconfigure(encoding='utf-8')
    files = sorted(x for x in os.listdir(sys.argv[1]) if x.endswith('.aaf'))
    check(files, 'nenhum AAF')
    for x in files:
        one(os.path.join(sys.argv[1], x), sys.argv[1])
