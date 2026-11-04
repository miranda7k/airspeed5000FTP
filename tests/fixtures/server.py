import socketserver, threading, xml.etree.ElementTree as ET
from pathlib import Path
import tempfile
from pyftpdlib.authorizers import DummyAuthorizer
from pyftpdlib.handlers import FTPHandler, DTPHandler
import logging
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
  cursor=0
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
   if command.find('.//GetClipList') is not None:
    if getattr(self,'no_list',False):
     self.request.sendall(b'<AMS><Reply Status="ERROR" ErrNum="9" Msg="GetClipList unavailable in fixture"/></AMS>')
     continue
    query=command.find('.//GetClipList')
    if query.attrib['ResetList']=='true':cursor=0
    ids=['0_88','0_89']+['0_'+str(i) for i in range(100,149)]
    page=ids[cursor:cursor+int(query.attrib['NumClips'])];cursor+=len(page)
    payload='<ClipList NumClips="'+str(len(page))+'">'+''.join('<Clip ID="'+id+'"/>' for id in page)+'</ClipList>'
   elif command.find('.//GetClipData') is not None:
    id=command.find('.//GetClipData').attrib['ID'];payload='<ClipData ID="VIDEO'+id+'" Name="Jornal da noite '+id+'" Codec="IMX-50" CreationDate="26/11/03 12:10:00" Len="00:02:30:00" TransferStatus="Idle" IngestStatus="Complete" Memo="Fixture sintética de teste" /><Paths Video="UNC-fixture-video" />'
   else:payload='<Version>Fixture</Version>'
   data=('<AMS><Reply Status="OK"/>'+payload+'</AMS>').encode()
   self.request.sendall(data[:17]);self.request.sendall(data[17:])
class DirectOnlyApi(Api):no_list=True
direct_server=socketserver.ThreadingTCPServer(('127.0.0.1',59452),DirectOnlyApi)
threading.Thread(target=direct_server.serve_forever,daemon=True).start()
server=socketserver.ThreadingTCPServer(('127.0.0.1',59451),Api)
threading.Thread(target=server.serve_forever,daemon=True).start()
a=DummyAuthorizer();a.add_anonymous(str(root),perm='elradfmwMT');FTPHandler.authorizer=a
class ListOnly(FTPHandler):
 def ftp_MLSD(self,path): self.respond('502 MLSD not supported by fallback fixture')
ListOnly.authorizer=a
class Denied(FTPHandler):
 def ftp_REST(self,line):self.respond('502 REST disabled by fixture')
 def ftp_STOR(self,file,mode='w'):self.respond('550 Write denied by fixture')
 def ftp_RETR(self,file):self.respond('450 Read temporarily unavailable')
Denied.authorizer=a
class FailedCompletion(DTPHandler):
 def handle_close(self):
  if not self._closed:
   self.transfer_finished=False
   self._resp=('426 Transfer aborted by final-response fixture', logging.getLogger('fixture').warning)
   self.close()
class FinalFailure(FTPHandler):pass
FinalFailure.authorizer=a
FinalFailure.dtp_handler=FailedCompletion
final_failure=FTPServer(('127.0.0.1',21213),FinalFailure)
negative=FTPServer(('127.0.0.1',21212),Denied)
fallback=FTPServer(('127.0.0.1',21211),ListOnly)
try:
 FTPServer(('127.0.0.1',21210),FTPHandler).serve_forever()
finally:
 final_failure.close_all();negative.close_all();fallback.close_all();server.shutdown();direct_server.shutdown();temporary.cleanup()
