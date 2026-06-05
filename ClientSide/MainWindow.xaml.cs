using System;
using System.IO;
using System.Linq;
using System.Net.Sockets;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using Microsoft.Win32;
using Newtonsoft.Json;
using ClientSide.Models;
using System.Collections.Generic;

namespace ClientSide
{
    public partial class MainWindow : Window
    {
        private TcpClient клиент;
        private NetworkStream поток;
        private string имя;
        private string выбранныйПолучатель = "";

        public MainWindow()
        {
            InitializeComponent();
            Closed += (s, e) => Отключиться();
        }

        private async void Подключиться_Click(object sender, RoutedEventArgs e)
        {
            if (string.IsNullOrWhiteSpace(ИмяПользователя.Text))
            {
                MessageBox.Show("Введите имя пользователя");
                return;
            }

            имя = ИмяПользователя.Text.Trim();
            try
            {
                клиент = new TcpClient();
                await клиент.ConnectAsync("127.0.0.1", 5000);
                поток = клиент.GetStream();

                Статус.Text = "Онлайн";
                Статус.Foreground = System.Windows.Media.Brushes.Green;
                КнопкаПодключить.IsEnabled = false;

                var регистрация = new ChatMessage
                {
                    Type = "Register",
                    Sender = имя,
                    Content = "Вошел в чат"
                };

                string jsonReg = JsonConvert.SerializeObject(регистрация);
                byte[] данныеReg = Encoding.UTF8.GetBytes(jsonReg);
                await поток.WriteAsync(данныеReg, 0, данныеReg.Length);
                await поток.FlushAsync();

                _ = ПриниматьСообщения();
                ДобавитьСообщение("--- Подключено к серверу ---");
            }
            catch
            {
                MessageBox.Show("Сервер не запущен!");
            }
        }

        private async Task ПриниматьСообщения()
        {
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
                        await Dispatcher.InvokeAsync(() => ОбработатьСообщение(сообщение));
                    }
                }
            }
            catch { }
            finally
            {
                Dispatcher.Invoke(Отключиться);
            }
        }

        private void ОбработатьСообщение(ChatMessage msg)
        {
            switch (msg.Type)
            {
                case "Text":
                    if (string.IsNullOrEmpty(msg.To))
                        ДобавитьСообщение($"{msg.Sender}: {msg.Content}");
                    else
                        ДобавитьСообщение($"[Лично] {msg.Sender}: {msg.Content}");
                    break;

                case "File":
                    var диалог = new SaveFileDialog { FileName = msg.FileName ?? "файл" };
                    if (диалог.ShowDialog() == true)
                    {
                        File.WriteAllBytes(диалог.FileName, msg.Data);
                        ДобавитьСообщение($"[Файл] {msg.Sender} отправил: {msg.FileName}");
                    }
                    break;

                case "UserList":
                    var пользователи = msg.Content?.Split(',', StringSplitOptions.RemoveEmptyEntries).ToList() ?? new List<string>();
                    пользователи.Remove(имя);
                    СписокПользователей.ItemsSource = пользователи;
                    break;
            }
        }

        private void ВыборПользователяИзменился(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
        {
            выбранныйПолучатель = СписокПользователей.SelectedItem?.ToString() ?? "";
            МеткаПолучателя.Text = string.IsNullOrEmpty(выбранныйПолучатель) ? "Всем:" : $"[{выбранныйПолучатель}]:";
        }

        private void СброситьПолучателя_Click(object sender, RoutedEventArgs e)
        {
            СписокПользователей.SelectedIndex = -1;
            выбранныйПолучатель = "";
            МеткаПолучателя.Text = "Всем:";
        }

        private async void Отправить_Click(object sender, RoutedEventArgs e)
        {
            if (клиент == null || !клиент.Connected || string.IsNullOrEmpty(ПолеСообщения.Text)) return;

            var сообщение = new ChatMessage
            {
                Type = "Text",
                Sender = имя,
                To = выбранныйПолучатель,
                Content = ПолеСообщения.Text
            };

            await ОтправитьНаСервер(сообщение);

            string кому = string.IsNullOrEmpty(выбранныйПолучатель) ? "всем" : выбранныйПолучатель;
            ДобавитьСообщение($"[Вы -> {кому}]: {ПолеСообщения.Text}");
            ПолеСообщения.Clear();
        }

        private async void Файл_Click(object sender, RoutedEventArgs e)
        {
            if (клиент == null || !клиент.Connected) return;
            var диалог = new OpenFileDialog();
            if (диалог.ShowDialog() == true)
            {
                ПрогрессФайла.Visibility = Visibility.Visible;
                ПрогрессФайла.IsIndeterminate = true;

                byte[] данные = await File.ReadAllBytesAsync(диалог.FileName);

                var сообщение = new ChatMessage
                {
                    Type = "File",
                    Sender = имя,
                    To = выбранныйПолучатель,
                    FileName = Path.GetFileName(диалог.FileName),
                    Data = данные
                };
                await ОтправитьНаСервер(сообщение);

                ПрогрессФайла.Visibility = Visibility.Collapsed;
                string кому = string.IsNullOrEmpty(выбранныйПолучатель) ? "всем" : выбранныйПолучатель;
                ДобавитьСообщение($"[Вы -> {кому}] отправили файл: {сообщение.FileName}");
            }
        }

        private async Task ОтправитьНаСервер(ChatMessage msg)
        {
            try
            {
                string json = JsonConvert.SerializeObject(msg);
                byte[] данные = Encoding.UTF8.GetBytes(json);
                await поток.WriteAsync(данные, 0, данные.Length);
                await поток.FlushAsync();
            }
            catch
            {
                MessageBox.Show("Соединение потеряно!");
                Отключиться();
            }
        }

        private void ДобавитьСообщение(string текст)
        {
            Чат.Items.Add($"[{DateTime.Now:HH:mm:ss}] {текст}");
            Чат.ScrollIntoView(Чат.Items[^1]);
        }

        private void Отключиться()
        {
            if (клиент != null)
            {
                клиент.Close();
                клиент = null;
            }
            Статус.Text = "Оффлайн";
            Статус.Foreground = System.Windows.Media.Brushes.Red;
            КнопкаПодключить.IsEnabled = true;
        }
    }
}