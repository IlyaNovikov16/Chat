using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading.Tasks;
using Newtonsoft.Json;
using ServerSide.Models;

namespace ServerSide
{
    class Program
    {
        private static Dictionary<string, TcpClient> пользователи = new Dictionary<string, TcpClient>();
        private static TcpListener сервер;

        static async Task Main(string[] args)
        {
            сервер = new TcpListener(IPAddress.Any, 5000);
            сервер.Start();
            Console.WriteLine("Сервер запущен на порту 5000");

            while (true)
            {
                TcpClient клиент = await сервер.AcceptTcpClientAsync();
                _ = ОбработатьКлиента(клиент);
            }
        }

        private static async Task ОбработатьКлиента(TcpClient клиент)
        {
            string имяПользователя = null;
            var поток = клиент.GetStream();

            try
            {
                while (true)
                {
                    byte[] буфер = new byte[1024 * 1024 * 5];
                    int прочитано = await поток.ReadAsync(буфер, 0, буфер.Length);

                    if (прочитано == 0) break;

                    string json = Encoding.UTF8.GetString(буфер, 0, прочитано);
                    var сообщение = JsonConvert.DeserializeObject<ChatMessage>(json);

                    if (сообщение != null)
                    {
                        if (сообщение.Type == "Register")
                        {
                            имяПользователя = сообщение.Sender;
                            пользователи[имяПользователя] = клиент;
                            Console.WriteLine($"[+] {имяПользователя} подключился. Всего: {пользователи.Count}");
                            await РазослатьСписокПользователей();
                            continue;
                        }

                        if (имяПользователя == null) continue;

                        if (!string.IsNullOrEmpty(сообщение.To))
                        {
                            await ОтправитьЛичное(сообщение.To, сообщение);
                            if (сообщение.To != сообщение.Sender)
                                await ОтправитьЛичное(сообщение.Sender, сообщение);
                        }
                        else
                        {
                            await РазослатьВсем(сообщение, сообщение.Sender);
                        }
                    }
                }
            }
            catch { }
            finally
            {
                if (имяПользователя != null)
                {
                    пользователи.Remove(имяПользователя);
                    Console.WriteLine($"[-] {имяПользователя} отключился. Всего: {пользователи.Count}");
                    await РазослатьСписокПользователей();
                }
                клиент.Close();
            }
        }

        private static async Task ОтправитьЛичное(string кому, ChatMessage сообщение)
        {
            if (пользователи.TryGetValue(кому, out TcpClient клиент) && клиент.Connected)
            {
                string json = JsonConvert.SerializeObject(сообщение);
                byte[] данные = Encoding.UTF8.GetBytes(json);
                await клиент.GetStream().WriteAsync(данные, 0, данные.Length);
                await клиент.GetStream().FlushAsync();
            }
        }

        private static async Task РазослатьВсем(ChatMessage сообщение, string исключить = null)
        {
            string json = JsonConvert.SerializeObject(сообщение);
            byte[] данные = Encoding.UTF8.GetBytes(json);

            foreach (var пара in пользователи)
            {
                if (пара.Key == исключить) continue;
                if (пара.Value.Connected)
                {
                    await пара.Value.GetStream().WriteAsync(данные, 0, данные.Length);
                    await пара.Value.GetStream().FlushAsync();
                }
            }
        }

        private static async Task РазослатьСписокПользователей()
        {
            var список = string.Join(",", пользователи.Keys);
            var сообщение = new ChatMessage
            {
                Type = "UserList",
                Sender = "Server",
                Content = список
            };
            await РазослатьВсем(сообщение);
        }
    }
}