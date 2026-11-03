import socketserver, threading, xml.etree.ElementTree as ET
from pathlib import Path
import tempfile
from pyftpdlib.authorizers import DummyAuthorizer
from pyftpdlib.handlers import FTPHandler
from pyftpdlib.servers import FTPServer
temporary=tempfile.TemporaryDirectory(prefix='airspeed-fixture-');root=Path(temporary.name)
(root/'0_88.mxf').write_bytes(b'x'*1024*1024)
(root/'0_89.mxf').write_bytes(b'y'*2000)
(root/'VIDEO0_88.mxf').write_bytes(b'x'*4096)
(root/'Jornal da noite 0_89.mxf').write_bytes(b'y'*3000)
(root/'pasta').mkdir(exist_ok=True)
# Synthetic XML: NOT captured from an AirSpeed. Never run on a production host.
# A busy response and one disconnect exercise retry/reconnect.
failed_once=False
failure_lock=threading.Lock()
class Api(socketserver.BaseRequestHandler):
 def handle(self):
  global failed_once
  busy_sent=False
  buf=b''
  while True:
   part=self.request.recv(8192)
   if not part:return
   buf+=part
   if b'</AMS>' not in buf:continue
   text=buf.decode();assert b'\x00' not in buf;buf=b''
   command=ET.fromstring(text)
   data_command=command.find('.//GetClipData')
   if data_command is not None:
    assert data_command.attrib['GetPaths']=='true' and data_command.attrib['GMT']=='false'
    if not busy_sent:
     busy_sent=True
     self.request.sendall(b'<AMS><Reply Status="ERROR" ErrNum="4" Msg="Busy fixture"/></AMS>')
     continue
    with failure_lock:
     if data_command.attrib['ID']=='0_89' and not failed_once:
      failed_once=True
      return
   if command.find('.//GetClipList') is not None:payload='<ClipList NumClips="2"><Clip ID="0_88"/><Clip ID="0_89"/></ClipList>'
   elif command.find('.//GetClipData') is not None:
    id=command.find('.//GetClipData').attrib['ID'];payload='<ClipData ID="VIDEO'+id+'" Name="Jornal da noite '+id+'" Codec="IMX-50" CreationDate="26/11/03 12:10:00" Len="00:02:30:00" TransferStatus="Idle" IngestStatus="Complete" Memo="Fixture sintética de teste" /><Paths Video="UNC-fixture-video" />'
   else:payload='<Version>Fixture</Version>'
   data=('<AMS><Reply Status="OK"/>'+payload+'</AMS>').encode()
   self.request.sendall(data[:17]);self.request.sendall(data[17:])
server=socketserver.ThreadingTCPServer(('127.0.0.1',59451),Api)
threading.Thread(target=server.serve_forever,daemon=True).start()
a=DummyAuthorizer();a.add_anonymous(str(root),perm='elradfmwMT');FTPHandler.authorizer=a
class ListOnly(FTPHandler):
 def ftp_MLSD(self,path): self.respond('502 MLSD not supported by fallback fixture')
ListOnly.authorizer=a
fallback=FTPServer(('127.0.0.1',21211),ListOnly)
try:
 FTPServer(('127.0.0.1',21210),FTPHandler).serve_forever()
finally:
 fallback.close_all();server.shutdown();temporary.cleanup()
