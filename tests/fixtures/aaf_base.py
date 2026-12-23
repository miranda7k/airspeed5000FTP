"""Extrai de um AAF gerado pelo pyaaf2 1.7.1 (MIT) tudo o que nao depende do clipe: MetaDictionary e Dictionary.
Uso: python aaf_base.py modelo.aaf assets/aaf-base.gz   (so no desenvolvimento; o programa nao usa Python)"""
import gzip, struct, sys
import aaf2.cfb as cfb

def main(source, target):
    out = bytearray()
    with open(source, 'rb') as f:
        c = cfb.CompoundFileBinary(f)
        def walk(path):
            for e in sorted(c.listdir(path), key=lambda x: x.name):
                p = path.rstrip('/') + '/' + e.name
                if p.startswith(('/Header-2/Content-', '/Header-2/Identifi-', '/Header-2/properties')):
                    continue
                name = p[1:].encode('utf-8')
                stream = e.type == 'stream'
                body = c.open(p, 'r').read() if stream else e.class_id.bytes_le
                out.extend(struct.pack('<BHI', 1 if stream else 0, len(name), len(body)) + name + body)
                if not stream:
                    walk(p)
        walk('/')
    with open(target, 'wb') as f:
        with gzip.GzipFile(filename='', mode='wb', fileobj=f, mtime=0) as g:
            g.write(bytes(out))
    print(len(out), 'bytes')

main(sys.argv[1], sys.argv[2])
