"""Leitor independente dos AAF do MM Central (pyaaf2 1.7.1, so no desenvolvimento).

Uso: python check_aaf.py pasta     (pasta criada por "MMCentral.Tests.exe checkin <ffmpeg> <pasta>")
Abre cada AAF, segue o master clip ate cada MXF e compara os descritores com os que o pyaaf2 deduz da propria midia."""
import os
import sys
import tempfile
from urllib.parse import unquote

import aaf2
from aaf2.mobs import MasterMob, SourceMob
from aaf2.mxf import MXFCDCIDescriptor, MXFFile, MXFMPEG2VideoDescriptor


def link_xdcam(self):
    # O 1.7.1 nao conhece o rotulo de compressao do XDCAM HD422; o do Avid e 4076.
    self.data['ResolutionID'] = 4076
    return MXFCDCIDescriptor.link(self)


MXFMPEG2VideoDescriptor.link = link_xdcam


def props(obj):
    out = {}
    for p in obj.properties():
        if p.name != 'Locator':
            v = p.value
            out[p.name] = str(getattr(v, 'auid', v))
    return out


EXTRA = ('SampledXOffset', 'SampledYOffset', 'DisplayWidth', 'DisplayHeight', 'DisplayXOffset', 'DisplayYOffset',
         'BlackReferenceLevel', 'WhiteReferenceLevel', 'ColorRange')


def clock_rate(mob):
    return [s.edit_rate for s in mob.slots if s.media_kind == 'Timecode'][0]


def check(ok, what):
    if not ok:
        raise SystemExit('FALHOU: ' + what)


def one(path, folder):
    tracks = []
    with aaf2.open(path, 'r') as f:
        masters = list(f.content.mastermobs())
        check(len(masters) == 1, 'um master clip')
        master = masters[0]
        files = [m for m in f.content.sourcemobs() if type(m.descriptor).__name__ != 'ImportDescriptor']
        origins = [m for m in f.content.sourcemobs() if m not in files]
        check(len(files) == len(list(master.slots)) and len(origins) == 1, 'um source mob por trilha e um original')
        origin = origins[0]
        clocks = [s.segment for s in origin.slots if s.media_kind == 'Timecode']
        check(len(clocks) == 1, 'timecode no original')
        clock, counts = clocks[0], {}
        for slot in master.slots:
            kind = slot.media_kind
            counts[kind] = counts.get(kind, 0) + 1
            check(slot.name == ('V' if kind == 'Picture' else 'A') + str(counts[kind]), 'nome da trilha ' + slot.name)
            check(slot['PhysicalTrackNumber'].value == counts[kind], 'numero da trilha')
            clip = slot.segment
            source = clip.mob
            check(isinstance(source, SourceMob), 'referencia da trilha ' + slot.name)
            target = source.slot_at(clip.slot_id)
            check(target.media_kind == kind and target.length == clip.length == slot.length, 'duracao da trilha ' + slot.name)
            check(target.edit_rate == slot.edit_rate == clock_rate(origin), 'cadencia da trilha ' + slot.name)
            back = target.segment.mob
            check(back is not None and back.mob_id == origin.mob_id, 'original da trilha ' + slot.name)
            end = origin.slot_at(target.segment.slot_id)
            check(end.media_kind == kind and end.length == clip.length and end.segment.mob_id.int == 0, 'fim da trilha ' + slot.name)
            url = [x['URLString'].value for x in source.descriptor['Locator']][0]
            name = unquote(url).split('/')[-1]
            media = os.path.join(folder, name)
            check(url.startswith('file:') and os.path.isfile(media), 'arquivo da trilha ' + name)
            ids = {p.mob_id for p in MXFFile(media).packages()}
            check(source.mob_id in ids, 'identificador de ' + name)
            mine = props(source.descriptor)
            with tempfile.TemporaryDirectory() as t:
                with aaf2.open(os.path.join(t, 'x.aaf'), 'w') as g:
                    linked = [m for m in MXFFile(media).link(g) if isinstance(m, SourceMob)][0]
                    theirs = props(linked.descriptor)
            # O FFmpeg deixa a duracao do video em zero no cabecalho; o MM Central grava a real.
            if kind == 'Picture':
                check(int(mine['Length']) == clip.length, 'duracao no descritor')
                for extra in EXTRA:
                    check(mine.pop(extra, None) is not None, extra)
                    theirs.pop(extra, None)
                theirs['Length'] = mine['Length']
            else:
                check(mine.pop('ContainerFormat', None) is not None, 'ContainerFormat')
                theirs.pop('ContainerFormat', None)
            check(mine == theirs, 'descritor de %s: %s' % (name, sorted(set(mine.items()) ^ set(theirs.items()))))
            tracks.append('%s=%d' % (slot.name, clip.length))
        check(clock is not None and clock.fps == 30, 'timecode')
        print('ok %s • %s • inicio %d%s • %s' % (os.path.basename(path), master.name, clock.start, ' DF' if clock.drop else '', ' '.join(tracks)))


if __name__ == '__main__':
    sys.stdout.reconfigure(encoding='utf-8')
    files = sorted(x for x in os.listdir(sys.argv[1]) if x.endswith('.aaf'))
    check(files, 'nenhum AAF')
    for x in files:
        one(os.path.join(sys.argv[1], x), sys.argv[1])
