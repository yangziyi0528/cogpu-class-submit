using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;

namespace CoGpu
{
    internal sealed class Envelope
    {
        public int v { get { return 2; } }
        public string id { get; set; }
        public string nonce { get; set; }
        public string wrap { get; set; }
        public string iv { get; set; }
        public string data { get; set; }
        public string tag { get; set; }
    }

    internal sealed class Delivery
    {
        private const string DirectoryUrl = "https://yangziyi0528.github.io/cogpu-class-submit/class-link.json";
        private const string RepositoryUrl = "https://api.github.com/repos/yangziyi0528/cogpu-class-submit/contents/class-link.json?ref=main";
        private static readonly JavaScriptSerializer Json = new JavaScriptSerializer { MaxJsonLength=32768, RecursionLimit=12 };
        private readonly Envelope packet;
        internal bool Submitted { get; private set; }
        internal bool PairExpired { get; private set; }
        internal string Receipt { get { return packet.id.Substring(0,8).ToUpperInvariant(); } }

        internal Delivery(Report report) { packet=Protect(report); }

        private static RSA PublicKey(string modulus)
        {
            var key = new RSACng();
            key.ImportParameters(new RSAParameters {
                Modulus=Convert.FromBase64String(modulus), Exponent=new byte[]{1,0,1}
            });
            return key;
        }

        private static bool Signed(string message, string signature)
        {
            using (var verifier=PublicKey(ReceiverKeys.Verify))
                return verifier.VerifyData(Encoding.ASCII.GetBytes(message),Convert.FromBase64String(signature),
                    HashAlgorithmName.SHA256,RSASignaturePadding.Pkcs1);
        }

        internal static Envelope Protect(Report report)
        {
            byte[] plain=Encoding.UTF8.GetBytes(Json.Serialize(report.Payload()));
            byte[] material=new byte[64], encKey=new byte[32], macKey=new byte[32];
            try
            {
                using (var rng=RandomNumberGenerator.Create()) rng.GetBytes(material);
                Buffer.BlockCopy(material,0,encKey,0,32);
                Buffer.BlockCopy(material,32,macKey,0,32);
                using (var rsa=PublicKey(ReceiverKeys.Encrypt))
                using (var aes=Aes.Create())
                using (var mac=new HMACSHA256(macKey))
                {
                    aes.Mode=CipherMode.CBC;
                    aes.Padding=PaddingMode.PKCS7;
                    aes.Key=encKey;
                    aes.GenerateIV();
                    using(var encrypt=aes.CreateEncryptor())
                    {
                        var e=new Envelope {
                            id=report.report_id, nonce=Guid.NewGuid().ToString("N"),
                            wrap=Convert.ToBase64String(rsa.Encrypt(material,RSAEncryptionPadding.OaepSHA256)),
                            iv=Convert.ToBase64String(aes.IV),
                            data=Convert.ToBase64String(encrypt.TransformFinalBlock(plain,0,plain.Length))
                        };
                        string signed=String.Join(".","CoGPU2",e.id,e.nonce,e.wrap,e.iv,e.data);
                        e.tag=Convert.ToBase64String(mac.ComputeHash(Encoding.ASCII.GetBytes(signed)));
                        return e;
                    }
                }
            }
            finally
            {
                foreach(byte[] b in new[]{plain,material,encKey,macKey}) Array.Clear(b,0,b.Length);
            }
        }

        private static string Value(Dictionary<string,object> doc,string key)
        {
            object value;
            return doc != null && doc.TryGetValue(key,out value) ? value as string ?? "" : "";
        }

        private static Dictionary<string,object> Exchange(string url, Envelope body, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            var request=(HttpWebRequest)WebRequest.Create(url);
            request.Method=body==null?"GET":"POST";
            request.Accept="application/json";
            request.UserAgent="CoGPU-Windows-Collector/1.1";
            request.AllowAutoRedirect=false;
            request.UseDefaultCredentials=false;
            request.Timeout=body==null?9500:13500;
            request.ReadWriteTimeout=request.Timeout;
            request.MaximumResponseHeadersLength=32;
            request.Headers[HttpRequestHeader.CacheControl]="no-cache";
            using(token.Register(request.Abort))
            {
                if(body!=null)
                {
                    byte[] data=Encoding.UTF8.GetBytes(Json.Serialize(body));
                    request.ContentType="application/json; charset=utf-8";
                    request.ContentLength=data.Length;
                    using(var stream=request.GetRequestStream())stream.Write(data,0,data.Length);
                }
                using(var response=(HttpWebResponse)request.GetResponse())
                {
                    if(response.StatusCode!=HttpStatusCode.OK && response.StatusCode!=HttpStatusCode.Created)
                        throw new InvalidDataException();
                    using(var reader=new StreamReader(response.GetResponseStream(),Encoding.UTF8))
                    {
                        char[] input=new char[32769];
                        int length=reader.ReadBlock(input,0,input.Length);
                        if(length==input.Length) throw new InvalidDataException();
                        return Json.Deserialize<Dictionary<string,object>>(new string(input,0,length));
                    }
                }
            }
        }

        internal static bool AllowedAddress(string origin)
        {
            return Regex.IsMatch(origin??"", @"\Ahttps://[a-z0-9-]{1,63}\.trycloudflare\.com\z",
                                 RegexOptions.CultureInvariant);
        }

        private static string FindReceiver(bool refresh, CancellationToken token)
        {
            Dictionary<string,object> info;
            if (refresh)
            {
                var file=Exchange(RepositoryUrl,null,token);
                string text=Encoding.UTF8.GetString(Convert.FromBase64String(Value(file,"content")));
                info=Json.Deserialize<Dictionary<string,object>>(text.TrimStart('\uFEFF'));
            }
            else info=Exchange(DirectoryUrl+"?t="+Guid.NewGuid().ToString("N"),null,token);
            string origin=Value(info,"origin");
            if(Value(info,"keyId")!=ReceiverKeys.Id || !AllowedAddress(origin)) throw new InvalidDataException();
            string nonce=Guid.NewGuid().ToString("N");
            var status=Exchange(origin+"/v2/status?nonce="+nonce,null,token);
            if(Value(status,"key_id")!=ReceiverKeys.Id || Value(status,"nonce")!=nonce ||
               !Signed("ready."+nonce,Value(status,"signature"))) throw new InvalidDataException();
            return origin;
        }

        internal bool TrySend(CancellationToken token)
        {
            // Every retry uses the same random report ID and encrypted payload.
            for(int attempt=0;attempt<3;attempt++)
            {
                if(attempt!=0 && token.WaitHandle.WaitOne(1400))return false;
                try
                {
                    string origin=FindReceiver(attempt==1,token);
                    token.ThrowIfCancellationRequested();
                    Submitted=true;
                    var receipt=Exchange(origin+"/v2/submit",packet,token);
                    string proof=String.Join(".","saved",packet.id,packet.nonce,packet.tag);
                    if(Value(receipt,"report_id")==packet.id && Signed(proof,Value(receipt,"signature")))return true;
                }
                catch(OperationCanceledException){return false;}
                catch(WebException e)
                {
                    using(var response=e.Response as HttpWebResponse)
                    {
                        if(response!=null && response.StatusCode==HttpStatusCode.Gone &&
                           response.ResponseUri.AbsolutePath=="/v2/submit")
                        {
                            PairExpired=true;
                            return false;
                        }
                    }
                }
                catch(IOException){}
                catch(InvalidDataException){}
                catch(FormatException){}
                catch(ArgumentException){}
                catch(InvalidOperationException){}
                catch(CryptographicException){}
            }
            return false;
        }
    }
}
