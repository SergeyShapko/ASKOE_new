
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using MaterialDesignThemes.Wpf;

namespace DriverTestWindow
{
    /// <summary>
    /// 
    /// </summary>
    public enum MessageType
    {
        /// <summary>
        /// Information
        /// </summary>
        Information,
        /// <summary>
        /// Warning
        /// </summary>
        Warning,
        /// <summary>
        /// Error
        /// </summary>
        Error
    }

    /// <summary>
    /// 
    /// </summary>
    public partial class MyMessageDialog : UserControl
    {
        /// <summary>
        /// 
        /// </summary>
        /// <param name="title"></param>
        /// <param name="message"></param>
        /// <param name="type"></param>
        public MyMessageDialog(
            string title,
            string message,
            MessageType type = MessageType.Information)
        {
            InitializeComponent();

            txtTitle.Text = title;
            txtMessage.Text = message;
            ///
            switch (type)
            {
                /// <summary>
                /// Information
                /// </summary>
                case MessageType.Information:
                    HeaderBorder.Background =
                        new SolidColorBrush(Color.FromRgb(25, 118, 210));
                    txtIcon.Text = "ℹ";
                    txtIcon.Foreground =
                        new SolidColorBrush(Color.FromRgb(25, 118, 210));
                    txtSubtitle.Text = "Інформаційне повідомлення";
                    break;
                /// <summary>
                /// Warning
                /// </summary>
                case MessageType.Warning:
                    HeaderBorder.Background =
                        new SolidColorBrush(Color.FromRgb(245, 158, 11));
                    txtIcon.Text = "⚠";
                    txtIcon.Foreground =
                        new SolidColorBrush(Color.FromRgb(245, 158, 11));
                    txtSubtitle.Text = "Потрібна ваша увага";
                    break;
                /// <summary>
                /// Error
                /// </summary>
                case MessageType.Error:
                    HeaderBorder.Background =
                        new SolidColorBrush(Color.FromRgb(198, 40, 40));
                    txtIcon.Text = "⚠";
                    txtIcon.Foreground =
                        new SolidColorBrush(Color.FromRgb(198, 40, 40));
                    txtSubtitle.Text = "Операцію не виконано";
                    break;
            }
        }
        /// <summary>
        /// 
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private void btnOk_Click(object sender, RoutedEventArgs e)
        {
            DialogHost.CloseDialogCommand.Execute(null, this);
        }
    }
}
