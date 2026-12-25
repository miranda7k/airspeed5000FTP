"""Extrai de um AAF em KLV as definicoes que nao dependem do clipe: primer, MetaDictionary e Dictionary.
Uso: python -I aaf_base.py modelo.aaf assets/aaf-base.gz   (so no desenvolvimento; o programa nao usa Python)

Cabecalho, identificacoes, mobs, nomes, datas e caminhos do modelo ficam de fora, e todos os identificadores de
objeto sao trocados. O que sobra sao as definicoes padrao do AAF e as extensoes que o SDK da Avid registra."""
import gzip, hashlib, sys

LOCAL = bytes.fromhex('060e2b34025301010d010101')
ROOT = bytes.fromhex('8053080036210804b3b398a51c9011d4')


def klvs(d):
    o = 0
    while o < len(d):
        n, h = d[o + 16], 17
        if n & 0x80:
            c = n & 0x7f
            n, h = int.from_bytes(d[o + 17:o + 17 + c], 'big'), 17 + c
        yield d[o:o + 16], d[o:o + h + n], d[o + h:o + h + n]
        o += h + n


def main(source, target):
    keep, ids = [], []
    for key, whole, value in klvs(open(source, 'rb').read()):
        if key.startswith(LOCAL) and key[13] == 1 and key[14] == 0x18:
            break
        if key.startswith(LOCAL) or key == ROOT:
            ids.append(value[4:20])
        if key.startswith(LOCAL) and key[13] == 1 and key[14] == 0x2f:
            continue
        keep.append(whole)
    data = b''.join(keep[1:])  # sem a particao
    for i in ids:
        data = data.replace(i, hashlib.sha256(b'mm-central' + i).digest()[:16])
    root = data.index(ROOT) + 25 + 24  # a raiz fecha com a posicao do diretorio, que muda a cada arquivo
    data = data[:root + 16] + bytes(8) + data[root + 24:]
    with open(target, 'wb') as f, gzip.GzipFile(filename='', mode='wb', fileobj=f, mtime=0) as g:
        g.write(data)
    print(len(data), 'bytes', len(ids), 'objetos')


main(sys.argv[1], sys.argv[2])
