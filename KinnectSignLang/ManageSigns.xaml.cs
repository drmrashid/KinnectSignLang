using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Data.SqlServerCe;
using Microsoft.Win32;
using System.Drawing;
using System.Data;
using System.IO;

namespace KinnectSignLang
{
    /// <summary>
    /// Interaction logic for ManageSigns.xaml
    /// </summary>
    public partial class ManageSigns : Window
    {
        public ManageSigns()
        {
            InitializeComponent();
            string connectionString = "Data Source = OmaniSignLang.sdf";
            string queryStringWords =
                "SELECT Word from Words;";


            // Create and open the connection in a using block. This 
            // ensures that all resources will be closed and disposed 
            // when the code exits. 
            using (SqlCeConnection connection =
                new SqlCeConnection(connectionString))
            {
                // Open the connection in a try/catch block.  
                try
                {
                    connection.Open();
                }
                catch (Exception ex)
                {
                }

                SqlCeCommand command = new SqlCeCommand(queryStringWords, connection);
                SqlCeDataReader readerWords = command.ExecuteReader();
                while (readerWords.Read())
                {
                    cmbSigns.Items.Add(readerWords[0].ToString());
                }
            }

        }

        private void btnAddPic_Click(object sender, RoutedEventArgs e)
        {
            OpenFileDialog dlg = new OpenFileDialog();
            dlg.Filter = "PNG files(*.png)|*.png|JPG files(*.jpg)|*.jpg|All files(*.*)|*.*";
            // dlg.Title="select sign pictuer";
            Nullable<bool> result = dlg.ShowDialog();
            if (result == true)
            {
                string picPath = dlg.FileName.ToString();
                System.Drawing.Image myImage = System.Drawing.Image.FromFile(picPath);
                using (System.Drawing.Bitmap dImg = new System.Drawing.Bitmap(myImage))
                {
                    using (MemoryStream ms = new MemoryStream())
                    {
                        dImg.Save(ms, System.Drawing.Imaging.ImageFormat.Bmp);

                        System.Windows.Media.Imaging.BitmapImage bImg = new System.Windows.Media.Imaging.BitmapImage();

                        bImg.BeginInit();
                        bImg.StreamSource = new MemoryStream(ms.ToArray());
                        bImg.EndInit();
                        imgSign.Source = null;
                        imgSign.Source = bImg;

                    }
                } System.IO.MemoryStream imgMemoryStream = new System.IO.MemoryStream();
                myImage.Save(imgMemoryStream, System.Drawing.Imaging.ImageFormat.Jpeg);
                byte[] imgByteData = imgMemoryStream.GetBuffer();
                //Store image bytes data into database
                SqlCeConnection scon = new SqlCeConnection("Data Source = OmaniSignLang.sdf");
                SqlCeCommand cmd = new SqlCeCommand("Update Words Set SignPic=@signPic Where Word=@Word", scon);
                cmd.Parameters.Add("@signPic", SqlDbType.Image).Value = imgByteData;
                cmd.Parameters.AddWithValue("@Word", cmbSigns.Text);
                scon.Open();
                cmd.ExecuteNonQuery();
                scon.Close();
            }

        }

        private void cmbSigns_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            string connectionString = "Data Source = OmaniSignLang.sdf";
            string queryStringWords =
                "SELECT SignPic, SignAudio from Words WHERE Word = @Word;";


            // Create and open the connection in a using block. This 
            // ensures that all resources will be closed and disposed 
            // when the code exits. 
            using (SqlCeConnection connection =
                new SqlCeConnection(connectionString))
            {
                // Open the connection in a try/catch block.  
                try
                {
                    connection.Open();
                }
                catch (Exception ex)
                {
                }

                SqlCeCommand command = new SqlCeCommand(queryStringWords, connection);
                command.Parameters.AddWithValue("@Word", cmbSigns.SelectedItem.ToString());
                SqlCeDataReader readerWords = command.ExecuteReader();
                if (readerWords.Read())
                {
                    imgSign.Source = null; 
                    if (readerWords[0] != DBNull.Value)
                    {
                        byte[] imgByteData = new byte[500000];
                        long bytesRead = readerWords.GetBytes(0, 0, imgByteData, 0, 500000);
                        Bitmap bitmap = new Bitmap(new System.IO.MemoryStream(imgByteData, 0, (int)bytesRead));
                        using (MemoryStream ms = new MemoryStream())
                        {
                            bitmap.Save(ms, System.Drawing.Imaging.ImageFormat.Bmp);

                            System.Windows.Media.Imaging.BitmapImage bImg = new System.Windows.Media.Imaging.BitmapImage();

                            bImg.BeginInit();
                            bImg.StreamSource = new MemoryStream(ms.ToArray());
                            bImg.EndInit();

                            imgSign.Source = bImg;
                            imgSign.InvalidateVisual();

                        }
                    }

                    txtAudio.Text = readerWords[1].ToString();
                }
            }

        }

        private void btnUpdate_Click(object sender, RoutedEventArgs e)
        {
            OpenFileDialog dlg = new OpenFileDialog();
            dlg.Filter = "MP3 files(*.mp3)|*.mp3|All files(*.*)|*.*";
            // dlg.Title="select sign pictuer";
            Nullable<bool> result = dlg.ShowDialog();
            if (result == true)
            {
                
                txtAudio.Text = dlg.SafeFileName.ToString();
                SqlCeConnection scon = new SqlCeConnection("Data Source = OmaniSignLang.sdf");
                SqlCeCommand cmd = new SqlCeCommand("Update Words Set SignAudio=@SignAudio Where Word=@Word", scon);
                cmd.Parameters.AddWithValue("@Word", cmbSigns.Text);
                cmd.Parameters.AddWithValue("@SignAudio", txtAudio.Text);
                scon.Open();
                cmd.ExecuteNonQuery();
                scon.Close();
            }
        }
    }
}
