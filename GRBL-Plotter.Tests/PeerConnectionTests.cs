/*  Komsu baglantilara iletmeyi dondurur.
 *
 *  1. port bir G-code satirinda (^2 ...) / (^3 ...) yorumu gorunce icindekini
 *  ikinci GRBL'e ya da ucuncu porttaki seri cihaza iletiyor. Bu yol akis sirasinda
 *  calistigi icin SerialProtocolTests'in besledigi satirlarla tetiklenmiyor -
 *  iletme metotlari dogrudan cagriliyor.
 *
 *  PeerConnection cikarilmadan ONCE bu davranis test edilmiyordu.
 */

using System;
using System.Collections.Generic;
using Xunit;

namespace GrblPlotter.Tests
{
    public class PeerConnectionTests
    {
        [Theory]
        [InlineData(2, "SendTo2ndGrbl")]
        [InlineData(3, "SendTo3rdCOM")]
        public void Forwards_comment_body_to_peer(int peer, string method)
        {
            using (SerialHarness h = new SerialHarness())
            {
                List<string> sent = h.ConnectPeer(peer);
                h.Call(method, "(^" + peer + " M3 S1000)");

                Assert.Equal(new[] { "M3 S1000" }, sent);
            }
        }

        [Theory]
        [InlineData(2, "SendTo2ndGrbl")]
        [InlineData(3, "SendTo3rdCOM")]
        public void Sends_nothing_when_peer_port_is_closed(int peer, string method)
        {
            using (SerialHarness h = new SerialHarness())
            {
                List<string> sent = h.ConnectPeer(peer, open: false);
                h.Call(method, "(^" + peer + " M3)");

                Assert.Empty(sent);
            }
        }

        [Theory]
        [InlineData(2, "SendTo2ndGrbl")]
        [InlineData(3, "SendTo3rdCOM")]
        public void Sends_nothing_when_line_has_no_comment(int peer, string method)
        {
            using (SerialHarness h = new SerialHarness())
            {
                List<string> sent = h.ConnectPeer(peer);
                h.Call(method, "G1 X10 Y20");

                Assert.Empty(sent);
            }
        }

        /// <summary>
        /// Yorum satirin basinda olmak zorunda degil.
        ///
        /// Eskiden bu girdide cakiyordu: iletme kodu cmt.Substring(start + 3, ...)
        /// yapiyordu, start satirdaki indis ama cmt zaten oradan basliyor - ofset iki
        /// kez sayiliyordu. start == 0 iken dogru sonuc verdigi icin fark edilmemis.
        /// Istisna TimerSerial_Tick'ten disari cikiyor ve System.Timers.Timer onu
        /// yutuyordu: kullaniciya hata ulasmiyor, satir gonderilmis sayilmadigi icin
        /// akis sessizce duruyordu.
        /// </summary>
        [Theory]
        [InlineData(2, "SendTo2ndGrbl")]
        [InlineData(3, "SendTo3rdCOM")]
        public void Forwards_comment_not_at_line_start(int peer, string method)
        {
            using (SerialHarness h = new SerialHarness())
            {
                List<string> sent = h.ConnectPeer(peer);
                h.Call(method, "G1 X10 (^" + peer + " M3)");

                Assert.Equal(new[] { "M3" }, sent);
            }
        }
    }
}
