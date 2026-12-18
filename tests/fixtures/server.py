import os, socketserver, threading, xml.etree.ElementTree as ET
from pathlib import Path
import tempfile
from pyftpdlib.authorizers import DummyAuthorizer
from pyftpdlib.handlers import FTPHandler, DTPHandler, ThrottledDTPHandler
import logging
from pyftpdlib.servers import FTPServer
temporary=tempfile.TemporaryDirectory(prefix='airspeed-fixture-');root=Path(temporary.name)
(root/'0_88.mxf').write_bytes(b'x'*1024*1024)
(root/'0_89.mxf').write_bytes(b'y'*2000)
(root/'VIDEO0_88.mxf').write_bytes(b'x'*4096)
(root/'Jornal da noite 0_89.mxf').write_bytes(b'y'*3000)
(root/'pasta').mkdir(exist_ok=True)
(root/'Programa de sabado.mxf').write_bytes(b'z'*4096)
# Synthetic XML: NOT captured from an AirSpeed. Never run on a production host.
# A busy response and one disconnect exercise retry/reconnect.
failed_once=False
failure_lock=threading.Lock()
if os.name=="posix": socketserver.ThreadingTCPServer.allow_reuse_address=True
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
    if getattr(self,'unknown_list',False):
     self.request.sendall(b'<AMS><Reply Status="OK"/><UnexpectedList Kind="fixture"/></AMS>')
     continue
    if getattr(self,'no_list',False):
     self.request.sendall(b'<AMS><Reply Status="ERROR" ErrNum="9" Msg="GetClipList unavailable in fixture"/></AMS>')
     continue
    query=command.find('.//GetClipList')
    if query.attrib['ResetList']=='true':cursor=0
    ids=['0_88','0_89']+['0_'+str(i) for i in range(100,149)]
    # Synthetic publication mapping only, not a device contract.
    if (root/'SYNTH01.mxf').exists():ids+=['0_9901']
    if (root/'0_777.mxf').exists():ids+=['0_777','0_778']
    if getattr(self,'clip_info',False):ids+=['0_150']
    if getattr(self,'publication',False):ids=['0_1','0_2','0_3']
    limit=min(int(query.attrib['NumClips']),20) if getattr(self,'clip_info',False) else int(query.attrib['NumClips'])
    page=ids[cursor:cursor+limit];cursor+=len(page)
    payload='<ClipList NumClips="'+str(len(page))+'">'+''.join('<Clip ID="'+id+'"/>' for id in page)+'</ClipList>'
    if getattr(self,'clip_info',False):payload='<TotalClips>'+str(len(ids))+'</TotalClips><NumClips>'+str(len(page))+'</NumClips><ClipInfo>'+''.join('<Clip ID="'+id+'" In="00:00:00:00" iIn="0" Out="00:01:00:00" iOut="1800" Name="Synthetic"/>' for id in page)+'</ClipInfo>'
   elif command.find('.//GetClipData') is not None:
    id=command.find('.//GetClipData').attrib['ID'];payload='<ClipData ID="VIDEO'+id+'" Name="Jornal da noite '+id+'" Codec="IMX-50" CreationDate="26/11/03 12:10:00" Len="00:02:30:00" TransferStatus="Idle" IngestStatus="Complete" Memo="Fixture sintética de teste" /><Paths Video="UNC-fixture-video" />'
    if getattr(self,'publication',False):
     assert id!='0_1', 'old ID queried'
     if id=='0_2':payload=payload.replace('VIDEO0_2','REALID')
     if id=='0_3':payload=payload.replace('VIDEO0_3','0_3').replace('Jornal da noite 0_3','BLIND')
    if id=='0_9901':payload=payload.replace('VIDEO0_9901','SYNTH01')
    if id=='0_150':payload=payload.replace('VIDEO0_150','SH0010SWPRODBL03EXIB').replace('Jornal da noite 0_150','Programa de sabado').replace('IngestStatus="Complete"','IngestStatus="Done"').replace('TransferStatus="Idle"','TransferStatus="Transferring"')
   else:payload='<Version>Fixture</Version>'
   if data_command is not None and data_command.attrib['ID'] in ('0_777','0_778'):payload=payload.replace('IngestStatus="Complete"','IngestStatus="Recording"')
   data=('<AMS><Reply Status="OK"/>'+payload+'</AMS>').encode()
   self.request.sendall(data[:17]);self.request.sendall(data[17:])
class PublicationApi(Api):publication=True
publication_server=socketserver.ThreadingTCPServer(('127.0.0.1',59455),PublicationApi)
threading.Thread(target=publication_server.serve_forever,daemon=True).start()
class ClipInfoApi(Api):clip_info=True
clip_info_server=socketserver.ThreadingTCPServer(('127.0.0.1',59454),ClipInfoApi)
threading.Thread(target=clip_info_server.serve_forever,daemon=True).start()
class UnknownListApi(Api):unknown_list=True
unknown_server=socketserver.ThreadingTCPServer(('127.0.0.1',59453),UnknownListApi)
threading.Thread(target=unknown_server.serve_forever,daemon=True).start()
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
class Compatible(FTPHandler):
 def on_connect(self): self.respond('120 Service will be ready shortly')
 def respond(self,text,*args,**kwargs):
  if text.startswith('229 '):text=text.replace('|','!')
  if text.startswith('226 '):text='250 Requested file action okay, completed'
  return super().respond(text,*args,**kwargs)
class RejectLogin(FTPHandler):
 def ftp_USER(self,line): self.respond('530 Login rejected by fixture')
class NoOptionalMetadata(ListOnly):
 metadata_calls=0
 def ftp_SIZE(self,path):
  type(self).metadata_calls+=1
  self.close()
 def ftp_MDTM(self,path):
  type(self).metadata_calls+=1
  self.respond('213 date-not-compatible')
 def ftp_LIST(self,path):
  if type(self).metadata_calls:self.respond('550 Optional metadata command must not run during refresh')
  else:super().ftp_LIST(path)
class BrokenMlsd(FTPHandler):
 mlsd_calls=0
 def ftp_MLSD(self,path):
  type(self).mlsd_calls+=1
  self.close()
 def ftp_LIST(self,path):
  if type(self).mlsd_calls>1:self.respond('550 MLSD probe repeated after known incompatibility')
  else:super().ftp_LIST(path)
class AutomationFtp(FTPHandler):
 mlsd_calls=0
 def ftp_MLSD(self,path):
  type(self).mlsd_calls+=1
  if type(self).mlsd_calls==1:super().ftp_MLSD(path)
  else:self.close()
 def ftp_LIST(self,path):
  if type(self).mlsd_calls>2:self.respond('550 Automation repeated broken MLSD')
  else:super().ftp_LIST(path)
 def ftp_MDTM(self,path):self.respond('213 date-not-compatible')
class BrokenWelcome(FTPHandler):
 connections=0
 def on_connect(self):
  type(self).connections+=1
  if type(self).connections==1:self.close()
class SlowData(ThrottledDTPHandler):write_limit=64*1024
class Slow(FTPHandler):dtp_handler=SlowData
automation_ftp=FTPServer(('127.0.0.1',21220),AutomationFtp)
broken_mlsd=FTPServer(('127.0.0.1',21218),BrokenMlsd)
broken_welcome=FTPServer(('127.0.0.1',21219),BrokenWelcome)
compatible=FTPServer(('127.0.0.1',21214),Compatible)
no_metadata=FTPServer(('127.0.0.1',21215),NoOptionalMetadata)
slow=FTPServer(('127.0.0.1',21216),Slow)
reject_login=FTPServer(('127.0.0.1',21217),RejectLogin)
final_failure=FTPServer(('127.0.0.1',21213),FinalFailure)
negative=FTPServer(('127.0.0.1',21212),Denied)
fallback=FTPServer(('127.0.0.1',21211),ListOnly)
try:
 FTPServer(('127.0.0.1',21210),FTPHandler).serve_forever()
finally:
 clip_info_server.shutdown();automation_ftp.close_all();unknown_server.shutdown();broken_mlsd.close_all();broken_welcome.close_all();compatible.close_all();no_metadata.close_all();slow.close_all();reject_login.close_all();final_failure.close_all();negative.close_all();fallback.close_all();server.shutdown();direct_server.shutdown();temporary.cleanup()
