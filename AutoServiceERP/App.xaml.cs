#nullable enable
using System;
using System.Globalization;
using System.Threading;
using System.Windows;
using System.Windows.Markup;
using System.Windows.Threading;
using AutoServiceERP.Data;

namespace AutoServiceERP
{
    /// <summary>
    /// Точка входу застосунку. Тут ініціалізується база даних (DatabaseService),
    /// після чого відкривається головне вікно.
    /// </summary>
    public partial class App : Application
    {
        /// <summary>Єдиний екземпляр сервісу БД для всього застосунку.</summary>
        public static DatabaseService Db { get; private set; } = null!;

        protected override void OnStartup(StartupEventArgs e)
        {
            // Українська культура: коми в десяткових числах, формат дат dd.MM.yyyy.
            // Мовні метадані WPF треба перевизначати до створення будь-яких елементів інтерфейсу.
            ConfigureUkrainianCulture();

            base.OnStartup(e);

            DispatcherUnhandledException += OnDispatcherUnhandledException;

            try
            {
                Db = new DatabaseService(); // створює autoservice.db, таблиці та початкові дані
            }
            catch (Exception ex)
            {
                MessageBox.Show(
                    "Не вдалося ініціалізувати базу даних:\n\n" + ex.Message,
                    "AutoService ERP — критична помилка",
                    MessageBoxButton.OK, MessageBoxImage.Error);
                Shutdown(1);
                return;
            }

            var window = new MainWindow();
            MainWindow = window;
            window.Show();
        }

        private static void ConfigureUkrainianCulture()
        {
            try
            {
                var culture = new CultureInfo("uk-UA");
                CultureInfo.DefaultThreadCurrentCulture = culture;
                CultureInfo.DefaultThreadCurrentUICulture = culture;
                Thread.CurrentThread.CurrentCulture = culture;
                Thread.CurrentThread.CurrentUICulture = culture;

                FrameworkElement.LanguageProperty.OverrideMetadata(
                    typeof(FrameworkElement),
                    new FrameworkPropertyMetadata(XmlLanguage.GetLanguage(culture.IetfLanguageTag)));
            }
            catch (CultureNotFoundException)
            {
                // Культура недоступна — працюємо з системною.
            }
            catch (InvalidOperationException)
            {
                // Метадані вже використано — залишаємо як є.
            }
        }

        private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
        {
            MessageBox.Show(
                "Сталася неочікувана помилка:\n\n" + e.Exception.Message,
                "AutoService ERP",
                MessageBoxButton.OK, MessageBoxImage.Error);
            e.Handled = true;
        }
    }
}
