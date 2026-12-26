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
        self.objects, self.primer, self.header, self.root = {}, {}, None, None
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
                elif key[12:15] == b'\x01\x03\x00' or key[12:14] == b'\x03\x00':
                    self.root = p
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
            check(tag in (0x3c0a, 0x0022) or key[12:15] == b'\x01\x01\x23' and tag in SIDS or a.primer[tag] in a.classes[key[12:16]], 'propriedade %04x em %s' % (tag, key[12:16].hex()))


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
        check(len(only) == 1 and only[0][0x4801] == c[0x1102] and n(slot[0x4801]) == n(c[0x1102]) == i + 1, 'trilha do arquivo')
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
        # O descritor e o mesmo no AAF e na midia; so dois rotulos de cor tem as metades trocadas no AAF.
        check(set(d) == set(same), 'propriedades do descritor de ' + name)
        for tag in set(d) - {0x3c0a, 0x2f01}:
            v = d[tag][8:] + d[tag][:8] if tag in (0x321a, 0x3219) else d[tag]
            check(v == same[tag], 'descritor %04x de %s: %s, %s' % (tag, name, v.hex(), same[tag].hex()))
        check(text(inside['locator']) == url, 'localizacao dentro de ' + name)
        if i == 0:
            check(n(d[0xfff6]) == 4073 and d[0x3002] == c[0x0202] and n(d[0xffd6]) == inside['index'] and n(d[0xfff1]) == 0x60000, 'formato Avid de ' + name)
        else:
            check(n(d[0xffec]) == 0x60000, 'formato Avid de ' + name)
        tracks.append(n(c[0x0202]))
    # Importacao, e nao fita: a fita com timecode acima de 26 segundos aparece offline.
    check(kind(tape[0x4701]) == 0x4a and tape[0x4402] == master[0x4402], 'origem importada')
    clock = [get(x[0x4803]) for x in slots(tape) if n(x[0x4801]) == 1][0]
    check(kind(clock[0x3c0a]) == 0x14 and n(clock[0x1502]) == 30, 'timecode')
    tags = {text(get(x)[0x5001]): get(x) for x in a.many(master[0xfffc])}
    length = get(a.many(tags['_EXPORT'][0xfff8])[0])[0x5003][17:].decode('utf-16-le').rstrip('\0')
    check(len(length) == 11 and length[2] in ':;', 'duracao escrita: ' + length)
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
            index, place = v, o
        elif not key.startswith('060e2b34'):
            check(False, 'objeto desconhecido %s em %s' % (key, name))
        last, o = (o, v), o + 25 + size
    grid = 0x20000
    end = parts[-1][0]
    check([p[:3] for p in parts] == [(0, '02', 256), (0x40020, '03', grid), (end, '04', grid)], 'particoes de ' + name)
    check(all(p[3] == p[0] and p[5] == end for p in parts) and [p[4] for p in parts] == [0, 0, 0x40020] and parts[0][6] == 0x40020 - 256 and [p[8:] for p in parts] == [(0, 0), (0, 1), (2, 0)], 'partes de ' + name)
    check(essence[0] == 0x60000 and place == end + grid - 57 and essence[2] == ('060e2b34010201010d01030115010601' if picture else '060e2b34010201010d01030116010201'), 'lugar da midia em ' + name)
    check(len(last[1]) == 40 and n(last[1][12:16]) == 1 and n(last[1][16:24]) == 0x40020 and n(last[1][28:36]) == end and n(last[1][36:]) == len(d) - last[0], 'fim de ' + name)
    check(n(a.root[0x0022]) == 8 and a.root[0x0002] == a.header[0x3c0a] and a.root[0x0001] in a.objects, 'raiz de ' + name)
    get = lambda uid: a.objects[uid][1]
    props_known(a, [x for x in a.objects.values() if x[0][12:14] == b'\x01\x01'])
    content = get(a.header[0x3b03])
    reel, whole, mine = [get(x) for x in a.many(content[0x1901])]
    check((whole[0x4401], whole[0x4402], mine[0x4401], reel[0x4401]) == (master[0x4401], master[0x4402], own, tape[0x4401]) and len(a.many(whole[0x4403])) == tracks, 'identificadores de ' + name)
    check(get(a.many(content[0x1902])[0])[0x2701] == own, 'dono da midia em ' + name)
    index_of(d[essence[0]:essence[0] + essence[1]], index, picture, name)
    descriptor = get(mine[0x4701])
    check(a.objects[reel[0x4701]][0][14] == 0x4a, 'origem importada em ' + name)
    return {'slot': get(a.many(mine[0x4403])[0]), 'descriptor': descriptor, 'locator': get(a.many(descriptor[0x2f01])[0])[0x4001], 'index': place - essence[0]}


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
        check(n(p[0x3f05]) == 3 and n(p[0x3f0d]) == 0 and not entries and len(media) % 3 == 0, 'indice de ' + name)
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
    check(len(rows) == 2 * len(frames) + 1 and n(p[0x3f0d]) == len(frames) and rows[-1][2] == 0x80 and n(rows[-1][3:]) == len(media), 'quadros no indice de ' + name)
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
