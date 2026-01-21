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
using System.Windows.Navigation;
using System.Windows.Shapes;
using Microsoft.Kinect;
using System.Collections;
using System.Timers;
using System.Windows.Threading;
using System.Data.SqlClient;
using System.Data.SqlServerCe;
using System.IO;

namespace KinnectSignLang
{
    /// <summary>
    /// Interaction logic for MainWindow.xaml
    /// </summary>
    public partial class MainWindow : Window
    {
        private KinectSensor sensor;
        private byte[] colorPixels;
        private WriteableBitmap colorBitmap;
        private Skeleton[] skeletonData;


        private ArrayList _video;
        private const int BufferSize = 32;
        private const int MinimumFrames = 6;
        private bool _capturing;
        private int _flipFlop;
        private const int Ignore = 4;
        private DtwSignRecognizer _dtw;


        private const int CaptureCountdownSeconds = 3;
        private DateTime _captureCountdown = DateTime.Now;

        private DispatcherTimer dispatcherTimer;

        private int selectedId;

        public MainWindow()
        {
            InitializeComponent();
            foreach (var potentialSensor in KinectSensor.KinectSensors)
            {
                if (potentialSensor.Status == KinectStatus.Connected)
                {
                    this.sensor = potentialSensor;
                    break;
                }

            }
            if (this.sensor != null)
            {
                this.sensor.ColorStream.Enable(ColorImageFormat.RgbResolution640x480Fps30);
                this.colorPixels = new byte[this.sensor.ColorStream.FramePixelDataLength];
                this.colorBitmap = new WriteableBitmap(this.sensor.ColorStream.FrameWidth, this.sensor.ColorStream.FrameHeight, 96.0, 96.0, PixelFormats.Bgr32, null);

                colorStreamImage.Source = colorBitmap;
                this.sensor.SkeletonStream.Enable();

                skeletonData = new Skeleton[sensor.SkeletonStream.FrameSkeletonArrayLength]; // Allocate ST data

                sensor.SkeletonFrameReady += new EventHandler<SkeletonFrameReadyEventArgs>(SensorSkeletonFrameReady); // Get Ready for Skeleton Ready Events

                this.sensor.Start();
                this.sensor.ColorFrameReady += this.SensorColorFrameReady;

            }
        }
        private void SensorSkeletonFrameReady(object sender, SkeletonFrameReadyEventArgs e)
        {
            using (SkeletonFrame skeletonFrame = e.OpenSkeletonFrame()) // Open the Skeleton frame
            {
                if (skeletonFrame != null && this.skeletonData != null) // check that a frame is available
                {
                    skeletonFrame.CopySkeletonDataTo(this.skeletonData); // get the skeletal information in this frame
                    Skeleton data = (from s in skeletonData
                                     where s.TrackingState == SkeletonTrackingState.Tracked
                                     select s).FirstOrDefault();
                    if (data != null)
                    {
                        selectedId = data.TrackingId;
                        DrawSkeleton(data);
                        ProcessSkeleton(data);
                    }
                }
            }
        }

        private void ProcessSkeleton(Skeleton data)
        {
            // Extract the coordinates of the points.
            var p = new Point[6];
            Point shoulderRight = new Point(), shoulderLeft = new Point();
            if (data != null)
            {
                foreach (Joint j in data.Joints)
                {
                    switch (j.JointType)
                    {
                        case JointType.HandLeft:
                            p[0] = new Point(j.Position.X, j.Position.Y);
                            break;
                        case JointType.WristLeft:
                            p[1] = new Point(j.Position.X, j.Position.Y);
                            break;
                        case JointType.ElbowLeft:
                            p[2] = new Point(j.Position.X, j.Position.Y);
                            break;
                        case JointType.ElbowRight:
                            p[3] = new Point(j.Position.X, j.Position.Y);
                            break;
                        case JointType.WristRight:
                            p[4] = new Point(j.Position.X, j.Position.Y);
                            break;
                        case JointType.HandRight:
                            p[5] = new Point(j.Position.X, j.Position.Y);
                            break;
                        case JointType.ShoulderLeft:
                            shoulderLeft = new Point(j.Position.X, j.Position.Y);
                            break;
                        case JointType.ShoulderRight:
                            shoulderRight = new Point(j.Position.X, j.Position.Y);
                            break;
                    }
                }
                // Centre the data
                var center = new Point((shoulderLeft.X + shoulderRight.X) / 2, (shoulderLeft.Y + shoulderRight.Y) / 2);
                for (int i = 0; i < 6; i++)
                {
                    p[i].X -= center.X;
                    p[i].Y -= center.Y;
                }
                // Normalization of the coordinates
                double shoulderDist =
                    Math.Sqrt(Math.Pow((shoulderLeft.X - shoulderRight.X), 2) +
                              Math.Pow((shoulderLeft.Y - shoulderRight.Y), 2));
                for (int i = 0; i < 6; i++)
                {
                    p[i].X /= shoulderDist;
                    p[i].Y /= shoulderDist;
                }
                pgbFrames.Value = _video.Count;
                // We need a minium number of frames before we start attempting to match sign against remembered sequences
                if (_video.Count > MinimumFrames && _capturing == false)
                {
                    string s = _dtw.Recognize(_video).Trim();


                    txtRecognizedSign.Text = "Recognised as: " + s;


                    if (!s.Contains("__UNKNOWN"))
                    {
                        DisplaySignImage(s);

                        PlayAudio(s);
                        // There was no match so reset the buffer
                        _video = new ArrayList();
                    }
                }
                // Ensures that we remember only the last x frames
                if (_video.Count > BufferSize)
                {
                    // If we are currently capturing and we reach the maximum buffer size then automatically store
                    if (_capturing)
                    {
                        StoreSign();
                    }
                    else
                    {
                        // Remove the first frame in the buffer
                        _video.RemoveAt(0);
                    }
                }
                // Decide which skeleton frames to capture. Only do so if the frames actually returned a number. 
                // For some reason my Kinect/PC setup didn't always return a double in range (i.e. infinity) even when standing completely within the frame.
                // TODO Weird. Need to investigate this
                if (!double.IsNaN(p[0].X))
                {
                    // Optionally register only 1 frame out of every n
                    _flipFlop = (_flipFlop + 1) % Ignore;
                    if (_flipFlop == 0)
                    {
                        var tmp = new double[p.Length * 2];
                        for (int i = 0; i < p.Length; i++)
                        {
                            tmp[2 * i] = p[i].X;
                            tmp[(2 * i) + 1] = p[i].Y;
                        }
                        _video.Add(tmp);
                    }
                }
            }

        }

        private void PlayAudio(string s)
        {
            string connectionString = "Data Source = OmaniSignLang.sdf";
            string queryStringWords =
                "SELECT SignAudio from Words WHERE Word = @Word;";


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
                command.Parameters.AddWithValue("@Word", s.Trim());
                SqlCeDataReader readerWords = command.ExecuteReader();
                if (readerWords.Read())
                {

                    mediaElement1.LoadedBehavior = MediaState.Manual;
                    mediaElement1.Source = new Uri(readerWords[0].ToString().Trim(), UriKind.RelativeOrAbsolute);
                    mediaElement1.Play();
                }
            }
        }

        private void DisplaySignImage(string s)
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
                command.Parameters.AddWithValue("@Word", s);
                SqlCeDataReader readerWords = command.ExecuteReader();
                if (readerWords.Read())
                {
                    imgSign.Source = null;
                    if (readerWords[0] != DBNull.Value)
                    {
                        byte[] imgByteData = new byte[500000];
                        long bytesRead = readerWords.GetBytes(0, 0, imgByteData, 0, 500000);
                        System.Drawing.Bitmap bitmap = new System.Drawing.Bitmap(new System.IO.MemoryStream(imgByteData, 0, (int)bytesRead));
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
                }
            }
        }
        private void StoreSign()
        {
            // Set the capturing? flag
            _capturing = false;
            txtStatus.Text = "Successfully recorded sign for " + cmbSigns.Text;
            // Add the current video buffer to the dtw sequences list
            //if (!cmbSigns.Text.StartsWith("@")) cmbSigns.Text = "@" + cmbSigns.Text;
            _dtw.AddOrUpdate(_video, cmbSigns.Text);
            // Scratch the _video buffer
            _video = new ArrayList();
            // Switch back to Read mode
            RecognizeSign();
        }
        private void RecognizeSign()
        {
            _capturing = false;
        }
        public void LoadSignsFromDatabase()
        {
            string signName = String.Empty;
            ArrayList frames = new ArrayList();
            double[] items = new double[12];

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
                    signName = readerWords[0].ToString();

                    using (SqlCeConnection connection2 =
                        new SqlCeConnection(connectionString))
                    {
                        // Open the connection in a try/catch block.  
                        try
                        {
                            connection2.Open();
                        }
                        catch (Exception ex)
                        {
                        }


                        string queryString = "SELECT LeftHandX, LeftHandY, LeftWristX, LeftWristY, LeftElbowX,LeftElbowY, RightElbowX,RightElbowY, RightWristX, RightWristY, RightHandX, RightHandY FROM Signs WHERE Word = @Word ORDER BY Word, Frame;";
                        SqlCeCommand command2 = new SqlCeCommand(queryString, connection2);
                        command2.Parameters.AddWithValue("@Word", signName);
                        SqlCeDataReader readerSigns = command2.ExecuteReader();
                        while (readerSigns.Read())
                        {
                            for (int i = 0; i < 12; i++)
                                items[i] = readerSigns.GetFloat(i);
                            frames.Add(items);
                            items = new double[12];
                        }
                        readerSigns.Close();
                    }
                    _dtw.AddOrUpdate(frames, signName);
                    cmbSigns.Items.Add(signName);
                    frames = new ArrayList();
                    signName = String.Empty;

                }
                readerWords.Close();
                txtStatus.Text = "Signs have been loaded from database !";

            }

        }
        private void DrawSkeleton(Skeleton data)
        {
            Brush brush = new SolidColorBrush(Colors.Blue);
            skeletonStreamImage.Children.Clear();
            //Draw bones
            skeletonStreamImage.Children.Add(GetBodySegment(data.Joints, brush, JointType.HipCenter, JointType.Spine, JointType.ShoulderCenter, JointType.Head));
            skeletonStreamImage.Children.Add(GetBodySegment(data.Joints, brush, JointType.ShoulderCenter, JointType.ShoulderLeft, JointType.ElbowLeft, JointType.WristLeft, JointType.HandLeft));
            skeletonStreamImage.Children.Add(GetBodySegment(data.Joints, brush, JointType.ShoulderCenter, JointType.ShoulderRight, JointType.ElbowRight, JointType.WristRight, JointType.HandRight));
            skeletonStreamImage.Children.Add(GetBodySegment(data.Joints, brush, JointType.HipCenter, JointType.HipLeft, JointType.KneeLeft, JointType.AnkleLeft, JointType.FootLeft));
            skeletonStreamImage.Children.Add(GetBodySegment(data.Joints, brush, JointType.HipCenter, JointType.HipRight, JointType.KneeRight, JointType.AnkleRight, JointType.FootRight));
            // Draw joints
            foreach (Joint joint in data.Joints)
            {
                Point jointPos = GetDisplayPosition(joint);
                Ellipse ellipse = new Ellipse
                {
                    Fill = brush,
                    Width = 10,
                    Height = 10,
                    Margin = new Thickness(jointPos.X, jointPos.Y, 0, 0)
                };
                skeletonStreamImage.Children.Add(ellipse);
            }
        }
        private Polyline GetBodySegment(JointCollection joints, Brush brush, params JointType[] ids)
        {
            PointCollection points = new PointCollection(ids.Length);
            for (int i = 0; i < ids.Length; ++i)
            {
                points.Add(GetDisplayPosition(joints[ids[i]]));
            }
            Polyline polyline = new Polyline();
            polyline.Points = points;
            polyline.Stroke = brush;
            polyline.StrokeThickness = 2;
            return polyline;
        }
        private Point GetDisplayPosition(Joint joint)
        {
            ColorImagePoint colorImgpoint = sensor.CoordinateMapper.MapSkeletonPointToColorPoint(joint.Position, ColorImageFormat.RgbResolution640x480Fps30);
            return new Point(colorImgpoint.X, colorImgpoint.Y);
        }

        private void SensorColorFrameReady(object sender, ColorImageFrameReadyEventArgs e)
        {
            using (ColorImageFrame colorFrame = e.OpenColorImageFrame())
            {
                if (colorFrame != null)
                {
                    colorFrame.CopyPixelDataTo(this.colorPixels);
                    // Write the pixel data into our bitmap
                    this.colorBitmap.WritePixels(
                      new Int32Rect(0, 0, this.colorBitmap.PixelWidth, this.colorBitmap.PixelHeight),
                      this.colorPixels,
                      this.colorBitmap.PixelWidth * sizeof(int),
                      0);



                }
            }
        }

        private void Window_Closing(object sender, System.ComponentModel.CancelEventArgs e)
        {
            if (sensor != null)
                sensor.Stop();
        }

        private void Window_Loaded(object sender, RoutedEventArgs e)
        {
            _dtw = new DtwSignRecognizer(12, 0.6, 2, 2, 10);
            _video = new ArrayList();

        }

        private void btnLoadSigns_Click(object sender, RoutedEventArgs e)
        {
            //LoadSignsFromFile();
            LoadSignsFromDatabase();

        }

        private void btnRecord_Click(object sender, RoutedEventArgs e)
        {
            if (sensor == null)
            {
                txtStatus.Text = "Kinect Sensor not detected !";
                return;
            }
            if (cmbSigns.Text.Equals(""))
            {
                txtStatus.Text = "Please enter the word before recording !";
                return;
            }
            _captureCountdown = DateTime.Now.AddSeconds(CaptureCountdownSeconds);
            dispatcherTimer = new System.Windows.Threading.DispatcherTimer();
            dispatcherTimer.Tick += new EventHandler(RecordCountdown);
            dispatcherTimer.Interval = new TimeSpan(0, 0, 1);
            dispatcherTimer.Start();
        }
        private void RecordCountdown(object sender, EventArgs e)
        {
            if (sender == dispatcherTimer)
            {
                if (DateTime.Now < _captureCountdown)
                {
                    txtStatus.Text = "Wait " + ((_captureCountdown - DateTime.Now).Seconds + 1) + " seconds";
                }
                else
                {
                    dispatcherTimer.Stop();
                    txtStatus.Text = "Recording Sign ...";
                    StartRecord();
                }
            }
        }
        private void StartRecord()
        {
            // Set the capturing? flag
            _capturing = true;
            txtStatus.Text = "Recording sign " + cmbSigns.Text;
            pgbFrames.Value = 0;
            // Clear the _video buffer and start from the beginning
            _video = new ArrayList();
        }

        private void btnSaveSigns_Click(object sender, RoutedEventArgs e)
        {
            SaveSignsToDatabase();
        }

        private void SaveSignsToDatabase()
        {
            string connectionString = "Data Source = OmaniSignLang.sdf";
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

                if (_dtw.Sequences != null)
                {
                    // Iterate through each sign
                    for (int signNum = 0; signNum < _dtw.Sequences.Count; signNum++)
                    {
                        /*
                         * string queryString = "DELETE FROM Words WHERE Word = @Word";

                        string paramValue = _dtw.Labels[signNum].ToString();
                        SqlCeCommand command = new SqlCeCommand(queryString, connection);
                        command.Parameters.AddWithValue("@Word", paramValue);
                        command.ExecuteNonQuery();
                         * */

                        string queryString = "DELETE FROM Signs WHERE Word = @Word";
                        string paramValue = _dtw.Labels[signNum].ToString();

                        SqlCeCommand command = new SqlCeCommand(queryString, connection);
                        command.Parameters.AddWithValue("@Word", paramValue);
                        command.ExecuteNonQuery();

                        queryString = "SELECT Word FROM Words WHERE Word=@Word";
                        command = new SqlCeCommand(queryString, connection);
                        command.Parameters.AddWithValue("@Word", paramValue);
                        SqlCeDataReader readerWords = command.ExecuteReader();
                        if (!readerWords.Read())
                        {
                            queryString = "INSERT INTO Words(Word) VALUES('" + paramValue + "')";
                            command = new SqlCeCommand(queryString, connection);
                            command.ExecuteNonQuery();
                        }
                        readerWords.Close();

                        int frameNum = 0;

                        //Iterate through each frame of this sign
                        foreach (double[] frame in ((ArrayList)_dtw.Sequences[signNum]))
                        {
                            queryString = "INSERT INTO Signs(Frame, Word, LeftHandX, LeftHandY, LeftWristX, LeftWristY, LeftElbowX,LeftElbowY, RightElbowX,RightElbowY, RightWristX, RightWristY, RightHandX, RightHandY) VALUES("
                                + "'" + frameNum + "',@Word";
                            foreach (double dub in (double[])frame)
                            {
                                queryString += ",'" + dub + "'";
                            }
                            queryString += ")";

                            command = new SqlCeCommand(queryString, connection);
                            command.Parameters.AddWithValue("@Word", paramValue);
                            command.ExecuteNonQuery();

                            frameNum++;
                        }
                    }
                }
                txtStatus.Text = "Signs have been saved to database !";
            }

        }


        private void TrackNextSkeleton()
        {
            if (this.sensor != null && this.sensor.SkeletonStream != null)
            {
                if (!this.sensor.SkeletonStream.AppChoosesSkeletons)
                {
                    this.sensor.SkeletonStream.AppChoosesSkeletons = true; // Ensure AppChoosesSkeletons is set
                }
                int closestID = 0;

                foreach (Skeleton skeleton in this.skeletonData.Where(s => s.TrackingState != SkeletonTrackingState.NotTracked))
                {
                    if (skeleton.TrackingId != selectedId)
                    {
                        closestID = skeleton.TrackingId;
                        selectedId = skeleton.TrackingId;
                        break;
                    }

                }

                if (closestID > 0)
                {
                    this.sensor.SkeletonStream.ChooseSkeletons(closestID); // Track this skeleton
                }
            }
        }
        private void TrackClosestSkeleton()
        {
            if (this.sensor != null && this.sensor.SkeletonStream != null)
            {
                if (!this.sensor.SkeletonStream.AppChoosesSkeletons)
                {
                    this.sensor.SkeletonStream.AppChoosesSkeletons = true; // Ensure AppChoosesSkeletons is set
                }

                float closestDistance = 10000f; // Start with a far enough distance
                int closestID = 0;

                foreach (Skeleton skeleton in this.skeletonData.Where(s => s.TrackingState != SkeletonTrackingState.NotTracked))
                {


                    if (skeleton.Position.Z < closestDistance)
                    {
                        closestID = skeleton.TrackingId;
                        closestDistance = skeleton.Position.Z;
                    }

                }

                if (closestID > 0)
                {
                    this.sensor.SkeletonStream.ChooseSkeletons(closestID); // Track this skeleton
                }
            }
        }

        private void btnClosestPerson_Click(object sender, RoutedEventArgs e)
        {
            TrackClosestSkeleton();
        }

        private void btnNextPerson_Click(object sender, RoutedEventArgs e)
        {
            TrackNextSkeleton();
        }

        private void btnManageSigns_Click(object sender, RoutedEventArgs e)
        {
            ManageSigns frmManageSigns = new ManageSigns();
            frmManageSigns.ShowDialog();
        }
        public void LoadSignsFromFile()
        {
            string fileLocation = "OmaniSignLang.txt";
            int itemCount = 0;
            string line;
            string gestureName = String.Empty;
            // TODO I'm defaulting this to 12 here for now as it meets my current need but I need to cater for variable lengths in the future
            ArrayList frames = new ArrayList();
            double[] items = new double[12];
            // Read the file and display it line by line.
            System.IO.StreamReader file = new System.IO.StreamReader(fileLocation);
            while ((line = file.ReadLine()) != null)
            {
                if (line.StartsWith("@"))
                {
                    gestureName = line.Substring(1).Trim();
                    continue;
                }
                if (line.StartsWith("~"))
                {
                    frames.Add(items);
                    itemCount = 0;
                    items = new double[12];
                    continue;
                }
                if (!line.StartsWith("----"))
                {
                    items[itemCount] = Double.Parse(line);
                }
                itemCount++;
                if (line.StartsWith("----"))
                {
                    _dtw.AddOrUpdate(frames, gestureName);
                    cmbSigns.Items.Add(gestureName);
                    frames = new ArrayList();
                    gestureName = String.Empty;
                    itemCount = 0;
                }
            }
            file.Close();
        }


    }
}
