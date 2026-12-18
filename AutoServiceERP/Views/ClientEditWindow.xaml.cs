#nullable enable
using System;
using System.Windows;
using System.Windows.Controls;
using AutoServiceERP.Data;
using AutoServiceERP.Models;

namespace AutoServiceERP.Views
{
    /// <summary>
    /// Модальне вікно додавання / редагування клієнта СТО.
    /// Зберігає зміни в БД самостійно; DialogResult = true означає, що дані змінено.
    /// </summary>
    public partial class ClientEditWindow : Window
    {
        private readonly DatabaseService _db;
        private readonly Client? _client;

        public ClientEditWindow(DatabaseService db, Client? client = null)
        {
            InitializeComponent();

            _db = db ?? throw new ArgumentNullException(nameof(db));
            _client = client;

            if (client == null)
            {
                Title = "Новий клієнт";
                HeaderText.Text = "Новий клієнт";
                return;
            }

            Title = "Редагування клієнта";
            HeaderText.Text = "Редагування клієнта";
            SubHeaderText.Text = client.FullName;

            // Копіюємо значення, а не редагуємо об'єкт із таблиці — «Скасувати» нічого не змінює.
            NameBox.Text = client.FullName;
            PhoneBox.Text = client.Phone;
            EmailBox.Text = client.Email;
            NotesBox.Text = client.Notes;
        }

        private void BtnSave_Click(object sender, RoutedEventArgs e)
        {
            HideError();

            string name = NameBox.Text.Trim();
            string phone = PhoneBox.Text.Trim();
            string email = EmailBox.Text.Trim();
            string notes = NotesBox.Text.Trim();

            if (name.Length == 0)
            {
                Fail("Вкажіть ПІБ клієнта.", NameBox);
                return;
            }

            if (email.Length > 0 && (!email.Contains('@') || !email.Contains('.')))
            {
                Fail("Вкажіть коректну адресу електронної пошти або залиште поле порожнім.", EmailBox);
                return;
            }

            var result = new Client
            {
                Id = _client?.Id ?? 0,
                FullName = name,
                Phone = phone,
                Email = email,
                Notes = notes
            };

            try
            {
                if (_client == null) _db.AddClient(result);
                else _db.UpdateClient(result);

                DialogResult = true;
            }
            catch (Exception ex)
            {
                ShowError("Не вдалося зберегти клієнта: " + ex.Message);
            }
        }

        private void Fail(string message, Control field)
        {
            ShowError(message);
            field.Focus();
        }

        private void ShowError(string message)
        {
            ErrorText.Text = message;
            ErrorText.Visibility = Visibility.Visible;
        }

        private void HideError()
        {
            ErrorText.Text = string.Empty;
            ErrorText.Visibility = Visibility.Collapsed;
        }
    }
}
