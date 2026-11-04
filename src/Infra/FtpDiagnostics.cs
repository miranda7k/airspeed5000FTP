using System;
using System.IO;
using System.Net;
namespace AirSpeed {
 public class FtpWireException:IOException {public readonly string Stage;public FtpWireException(string stage,string reason):base("FTP ["+stage+"]: "+reason){Stage=stage;}}
 public class FtpReplyException:IOException {
  public readonly string Stage;public readonly int Code;
  public FtpReplyException(string stage,int code):base("FTP "+stage+": resposta "+code){Stage=stage;Code=code;}
 }
 public static class FtpDiagnostics {
  public static bool Protocol(Exception error){WebException web=error as WebException;return error is ProtocolViolationException||(web!=null&&web.Status==WebExceptionStatus.ServerProtocolViolation);}
  public static bool Authentication(Exception error){FtpReplyException reply=error as FtpReplyException;if(reply!=null)return reply.Code==530||reply.Code==532;WebException web=error as WebException;FtpWebResponse response=web==null?null:web.Response as FtpWebResponse;return response!=null&&((int)response.StatusCode==530||(int)response.StatusCode==532);}
  public static string Describe(Exception error){
   int code=0;string stage="";FtpReplyException reply=error as FtpReplyException;if(reply!=null){code=reply.Code;stage=" ["+reply.Stage+"]";}
   WebException web=error as WebException;if(web!=null){FtpWebResponse response=web.Response as FtpWebResponse;if(response!=null)code=(int)response.StatusCode;}
   if(code==530)return "FTP 530"+stage+": autenticação recusada ou sessão não autenticada; confira usuário, senha e permissões de login.";
   if(code==532)return "FTP 532"+stage+": o servidor exige uma conta adicional para esta operação.";
   if(code==421)return "FTP 421"+stage+": servidor indisponível ou limite de conexões atingido.";
   if(code==425)return "FTP 425"+stage+": não foi possível abrir o canal de dados; confira modo passivo/ativo e rede.";
   if(code==426)return "FTP 426"+stage+": o servidor interrompeu a transferência; parcial preservado.";
   if(code==550)return "FTP 550"+stage+": arquivo/caminho indisponível ou operação sem permissão.";
   if(Protocol(error))return "Resposta FTP incompatível com o protocolo esperado (protocol violation); isso não comprova senha incorreta. Operação interrompida sem declarar sucesso.";
   return error.Message;
  }
 }
}
