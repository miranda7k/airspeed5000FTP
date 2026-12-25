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


# Nos arquivos Avid descritos pelo bmx, IndexSID e BodySID ficam no primer, mas nao na classe EssenceData.
SIDS = {0x3f06, 0x3f07}


def props_known(a, objects):
    for key, p in objects:
        for tag in p:
            check(tag in a.primer, 'propriedade %04x fora do primer' % tag)
            check(tag == 0x3c0a or key[12:15] == b'\x01\x01\x23' and tag in SIDS or a.primer[tag] in a.classes[key[12:16]], 'propriedade %04x em %s' % (tag, key[12:16].hex()))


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
        inside = avid_mxf(media, i == 0, master, tape, source[0x4401], len(slots(master)))
        body = (n(inside['slot'][0x4801]), n(inside['slot'][0x4804]))
        same = inside['descriptor']
        check(body == (n(only[0][0x4801]), n(only[0][0x4804])), 'trilha dentro de %s: %s' % (name, body))
        if i == 0:
            for tag in (0x3001, 0x3002, 0x3004, 0x3201, 0x3202, 0x3203, 0x3204, 0x3205, 0x3208, 0x3209, 0x320c, 0x320d, 0x320e, 0x3301, 0x3302, 0x3303, 0x3304, 0x3305, 0x3306, 0x3308):
                check(d[tag] == same[tag], 'descritor %04x de %s: %s, %s' % (tag, name, d[tag].hex(), same[tag].hex()))
            check(d[0xfff6] == same[0xfff6] and n(d[0xfff6]) == 4073 and d[0x3002] == c[0x0202], 'formato Avid de ' + name)
        else:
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


def avid_mxf(path, picture, master, tape, own, tracks):
    """O MXF como a Avid grava: lugares fixos, dicionarios, os mesmos identificadores do AAF e um indice que acha todos os quadros."""
    name, d = os.path.basename(path), open(path, 'rb').read()
    a, o, parts, last = Aaf(path), 0, [], None
    while o < len(d):
        key, size = d[o:o + 16].hex(), n(d[o + 17:o + 25])
        v = d[o + 25:o + 25 + size]
        if key[:24] == '060e2b34020501010d010201' and key[26:28] in ('02', '03', '04'):
            parts.append((o, key[26:28], n(v[4:8]), n(v[8:16]), n(v[16:24]), n(v[24:32]), n(v[32:40]), n(v[40:48]), n(v[48:52]), n(v[60:64])))
        elif key.startswith('060e2b34010201010'):
            essence = (o + 25, size, key)
        elif key == '060e2b34025301010d01020101100100':
            index = v
        elif key == '8053080036210804b3b398a51c9011d4':
            root = v
        elif key == '9613b38a87348746f10296f056e04d2a':
            directory = (o, v)
        last, o = (o, v), o + 25 + size
    grid = 0x20000 if picture else 0x1000
    end = parts[-1][0]
    check([p[:3] for p in parts] == [(0, '02', 256), (0x40020, '03', grid), (end, '04', 256)], 'particoes de ' + name)
    check(all(p[3] == p[0] and p[5] == end for p in parts) and [p[4] for p in parts] == [0, 0, 0x40020] and parts[0][6] == 0x40020 - 256 and [p[8:] for p in parts] == [(0, 0), (0, 1), (2, 0)], 'partes de ' + name)
    check(essence[0] == 0x40000 + grid and essence[2] == ('060e2b34010201010e04030115010301' if picture else '060e2b34010201010d01030116010201'), 'lugar da midia em ' + name)
    check(len(last[1]) == 40 and n(last[1][12:16]) == 1 and n(last[1][16:24]) == 0x40020 and n(last[1][28:36]) == end and n(last[1][36:]) == len(d) - last[0], 'fim de ' + name)
    # O diretorio diz onde esta cada objeto.
    at, v = directory
    check(n(root[40:48]) == at and n(v[:8]) == len(a.objects) + 1, 'diretorio de ' + name)
    for i in range(9, len(v), 25):
        where = n(v[i + 16:i + 24])
        check(d[where + 29:where + 45] == v[i:i + 16], 'objeto fora do lugar em ' + name)
    get = lambda uid: a.objects[uid][1]
    props_known(a, [x for x in a.objects.values() if x[0][12:14] == b'\x01\x01'])
    ext = lambda u: next(a.header[t] for t, x in a.primer.items() if x.hex() == u)
    check(ext('ae5878e041454179ffdd41e1ae2c49c6') == master[0x4401] and ext('8b2f680dff611381abf1b7718efd4802') == own, 'identificadores no cabecalho de ' + name)
    content = get(a.header[0x3b03])
    whole, mine, reel = [get(x) for x in a.many(content[0x1901])]
    check((whole[0x4401], whole[0x4402], mine[0x4401], reel[0x4401]) == (master[0x4401], master[0x4402], own, tape[0x4401]) and len(a.many(whole[0x4403])) == tracks, 'identificadores de ' + name)
    check(get(a.many(content[0x1902])[0])[0x2701] == own, 'dono da midia em ' + name)
    index_of(d[essence[0]:essence[0] + essence[1]], index, picture, name)
    return {'slot': get(a.many(mine[0x4403])[0]), 'descriptor': get(mine[0x4701])}


def index_of(media, v, picture, name):
    p, q = {}, 0
    while q < len(v):
        tag, size = n(v[q:q + 2]), n(v[q + 2:q + 4])
        if tag == 0x3f0a:
            entries = v[q + 12:]
            check(size in (len(v) - q - 4, 0xffff) and n(v[q + 4:q + 8]) * 11 == len(entries), 'tamanho do indice de ' + name)
            break
        p[tag] = v[q + 4:q + 4 + size]
        q += 4 + size
    if not picture:
        check(n(p[0x3f05]) == 3 and n(p[0x3f0d]) * 3 == len(media), 'indice de ' + name)
        return
    # Cada quadro procurado de novo na midia: onde comeca, tipo e lugar na exibicao.
    frames, start, at = [], None, media.find(b'\0\0\1')
    while at >= 0:
        code = media[at + 3]
        if code in (0, 0xb3, 0xb8) and start is None:
            start = at
        if code == 0:
            head = n(media[at + 4:at + 6])
            frames.append((start, head >> 6, head >> 3 & 7, media.find(b'\0\0\1\xb8', start, at) >= 0))
            start = None
        at = media.find(b'\0\0\1', at + 3)
    rows = [entries[i:i + 11] for i in range(0, len(entries), 11)]
    check(len(rows) == 2 * len(frames) + 1 and n(p[0x3f0d]) == len(frames) and n(rows[-1][3:]) == len(media), 'quadros no indice de ' + name)
    group = 0
    for i, (where, turn, kind, opens) in enumerate(frames):
        a, b = rows[2 * i], rows[2 * i + 1]
        if opens:
            group = i
        check(a == b and n(a[3:]) == where and a[2] & 0x30 == {1: 0, 2: 0x20, 3: 0x30}[kind], 'quadro %d de %s' % (i, name))
        shown = int.from_bytes(rows[2 * (group + turn)][:1], 'big', signed=True) // 2
        check(group + turn + shown == i, 'ordem do quadro %d de %s' % (i, name))
        key = i + int.from_bytes(a[1:2], 'big', signed=True) // 2
        check(0 <= key <= i and frames[key][2] == 1, 'quadro-chave %d de %s' % (i, name))


if __name__ == '__main__':
    sys.stdout.reconfigure(encoding='utf-8')
    files = sorted(x for x in os.listdir(sys.argv[1]) if x.endswith('.aaf'))
    check(files, 'nenhum AAF')
    for x in files:
        one(os.path.join(sys.argv[1], x), sys.argv[1])
