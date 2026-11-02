using System;
using System.Linq;
using OpenCvSharp;

class ColorTracker {
   // Results is there in the Output folder as Output1.png
   void TrackObject() {
      using var capture = new VideoCapture (0);
      if (!capture.IsOpened ()) { Console.WriteLine ("Could not open camera"); return; }

      capture.Set (VideoCaptureProperties.AutoExposure, 0.25);
      capture.Set (VideoCaptureProperties.AutoWB, 0);
      Console.WriteLine ("Showing feed. Esc to quit. Press P to print the centre pixel's HSV.");

      int hLow = 20, sLow = 40, vLow = 120, hHigh = 35, sHigh = 255, vHigh = 255;
      int minArea = 2000;

      var kernel = Cv2.GetStructuringElement (MorphShapes.Rect, new Size (9, 9));

      using var frame = new Mat ();
      using var hsv = new Mat ();
      using var mask = new Mat ();

      while (true) {
         capture.Read (frame);
         if (frame.Empty ()) break;

         // BGR -> HSV
         Cv2.CvtColor (frame, hsv, ColorConversionCodes.BGR2HSV);

         // Build the mask from the current slider values
         var lower = new Scalar (hLow, sLow, vLow);
         var upper = new Scalar (hHigh, sHigh, vHigh);
         Cv2.InRange (hsv, lower, upper, mask);

         // Open removes specks, Close fills gaps
         Cv2.MorphologyEx (mask, mask, MorphTypes.Open, kernel);
         Cv2.MorphologyEx (mask, mask, MorphTypes.Close, kernel);

         // Contours
         Cv2.FindContours (mask, out Point[][] contours, out _,
                          RetrievalModes.External, ContourApproximationModes.ApproxSimple);

         var big = contours.Where (c => Cv2.ContourArea (c) >= minArea).ToArray ();
         Cv2.DrawContours (frame, big, -1, Scalar.Green, 2);

         // Segregation.
         if (big.Length > 0) {
            var biggest = big.OrderByDescending (c => Cv2.ContourArea (c)).First ();
            double area = Cv2.ContourArea (biggest);
            Rect box = Cv2.BoundingRect (biggest);
            Cv2.Rectangle (frame, box, Scalar.Red, 2);
            Cv2.PutText (frame, $"area {area:0}", new Point (box.X, Math.Max (box.Y - 10, 15)),
                        HersheyFonts.HersheySimplex, 0.6, Scalar.Yellow, 2);
            var centre = new Point (box.X + box.Width / 2, box.Y + box.Height / 2);
            Cv2.Circle (frame, centre, 5, Scalar.Red, -1);
         }

         var mid = new Point (frame.Cols / 2, frame.Rows / 2);
         Cv2.DrawMarker (frame, mid, Scalar.White, MarkerTypes.Cross, 20, 1);

         Cv2.ImShow ("Cam-Frame", frame);
         Cv2.ImShow ("Mask", mask);

         int key = Cv2.WaitKey (1);
         if (key == 27) break;
         if (key == 'p' || key == 'P') {
            Vec3b c = hsv.At<Vec3b> (mid.Y, mid.X);
            Console.WriteLine ($"Centre pixel  H={c.Item0}  S={c.Item1}  V={c.Item2}");
         }
      }
      Cv2.DestroyAllWindows ();
   }
}