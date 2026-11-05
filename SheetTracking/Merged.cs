using System;
using System.Collections.Generic;
using System.Linq;
using OpenCvSharp;

// for math refer : https://github.com/Sadx2735/MathBase/blob/main/LA/LA1.1.md

class Program {
   // ---------------- shared state (mouse callbacks run on the GUI thread) ----------------
   static readonly object Lock = new ();
   static readonly List<Point2f> SrcPts = new ();   // the 4 corners clicked in the camera view
   static Point2f? CamClick = null;                 // a click in the camera window (after setup)
   static Point2f? WarpClick = null;                // a click in the warped window (after setup)

   // Size of the "other plane". Use real-world units if you like (e.g. 210 x 297 for A4 in mm).
   const int W = 400;
   const int H = 600;

   // ---------------- BROWN in HSV ----------------
   // Brown = dark, dull orange. Low hue (orange zone), medium saturation, low-to-medium brightness.
   static int hLow = 8,  sLow = 80,  vLow = 40;
   static int hHigh = 22, sHigh = 255, vHigh = 200;
   static int minArea = 1500;

   static void Main () {
      using var capture = new VideoCapture (0);
      if (!capture.IsOpened ()) { Console.WriteLine ("Could not open camera"); return; }

      capture.Set (VideoCaptureProperties.AutoExposure, 0.25);
      capture.Set (VideoCaptureProperties.AutoWB, 0);

      Console.WriteLine ("1) Click the 4 corners: top-left, top-right, bottom-right, bottom-left.");
      Console.WriteLine ("2) A brown object is then tracked and its position shown in both planes.");
      Console.WriteLine ("   Click anywhere to map a point.  P = print centre HSV,  R = reset,  Esc = quit.");

      Point2f[] dstPts = {
         new Point2f (0, 0),
         new Point2f (W, 0),
         new Point2f (W, H),
         new Point2f (0, H)
      };

      Cv2.NamedWindow ("Camera");
      Cv2.NamedWindow ("Warped");
      Cv2.SetMouseCallback ("Camera", OnCameraMouse);
      Cv2.SetMouseCallback ("Warped", OnWarpedMouse);

      Mat homography = null;   // camera -> plane
      Mat inverse = null;      // plane  -> camera

      var kernel = Cv2.GetStructuringElement (MorphShapes.Rect, new Size (9, 9));

      using var frame = new Mat ();
      using var hsv = new Mat ();
      using var mask = new Mat ();
      using var warped = new Mat (new Size (W, H), MatType.CV_8UC3, Scalar.Black);

      while (true) {
         capture.Read (frame);
         if (frame.Empty ()) break;

         Point2f[] pts;
         Point2f? camClick, warpClick;
         lock (Lock) { pts = SrcPts.ToArray (); camClick = CamClick; warpClick = WarpClick; }

         // ---- 1. draw the corners collected so far ----
         for (int i = 0; i < pts.Length; i++) {
            var p = ToPoint (pts[i]);
            Cv2.Circle (frame, p, 6, Scalar.Yellow, -1);
            Cv2.PutText (frame, $"{i + 1} ({p.X},{p.Y})", p + new Point (8, -8),
                         HersheyFonts.HersheySimplex, 0.5, Scalar.Yellow, 1);
            if (i > 0) Cv2.Line (frame, ToPoint (pts[i - 1]), p, Scalar.Yellow, 2);
         }
         if (pts.Length == 4) Cv2.Line (frame, ToPoint (pts[3]), ToPoint (pts[0]), Scalar.Yellow, 2);

         // ---- 2. build the homography once we have 4 points ----
         if (pts.Length == 4 && homography == null) {
            homography = Cv2.GetPerspectiveTransform (pts, dstPts);   // 3x3
            inverse = homography.Inv ();
            Console.WriteLine ("Homography (camera -> plane):");
            Console.WriteLine (Cv2.Format (homography));
         }

         var mid = new Point (frame.Cols / 2, frame.Rows / 2);

         if (homography == null) {
            Cv2.PutText (frame, $"Click corner {pts.Length + 1} of 4", new Point (10, 25),
                         HersheyFonts.HersheySimplex, 0.7, Scalar.Red, 2);
            Cv2.DrawMarker (frame, mid, Scalar.White, MarkerTypes.Cross, 20, 1);
         } else {
            // ---- 3. warp the live frame into the flat plane ----
            Cv2.WarpPerspective (frame, warped, homography, new Size (W, H));

            // ---- 4. find the brown object in the CAMERA image ----
            Cv2.CvtColor (frame, hsv, ColorConversionCodes.BGR2HSV);
            Cv2.InRange (hsv, new Scalar (hLow, sLow, vLow), new Scalar (hHigh, sHigh, vHigh), mask);
            Cv2.MorphologyEx (mask, mask, MorphTypes.Open, kernel);    // remove specks
            Cv2.MorphologyEx (mask, mask, MorphTypes.Close, kernel);   // fill gaps

            Cv2.FindContours (mask, out Point[][] contours, out _,
                              RetrievalModes.External, ContourApproximationModes.ApproxSimple);
            var big = contours.Where (c => Cv2.ContourArea (c) >= minArea).ToArray ();
            Cv2.DrawContours (frame, big, -1, Scalar.Green, 2);

            if (big.Length > 0) {
               var biggest = big.OrderByDescending (c => Cv2.ContourArea (c)).First ();
               Rect box = Cv2.BoundingRect (biggest);
               var centreCam = new Point2f (box.X + box.Width / 2f, box.Y + box.Height / 2f);

               // ---- 5. push the result through the homography into the plane ----
               Point2f centrePlane = Cv2.PerspectiveTransform (new[] { centreCam }, homography)[0];

               // map the whole outline too, so you see the object's true shape in the flat plane
               Point2f[] outlineCam = biggest.Select (p => new Point2f (p.X, p.Y)).ToArray ();
               Point[] outlinePlane = Cv2.PerspectiveTransform (outlineCam, homography).Select (ToPoint).ToArray ();
               Cv2.Polylines (warped, new[] { outlinePlane }, true, Scalar.Green, 2);

               // camera view
               Cv2.Rectangle (frame, box, Scalar.Red, 2);
               DrawDot (frame, centreCam, Scalar.Red, $"brown cam ({centreCam.X:0},{centreCam.Y:0})");

               // plane view
               bool inside = centrePlane.X >= 0 && centrePlane.X < W && centrePlane.Y >= 0 && centrePlane.Y < H;
               DrawDot (warped, centrePlane, inside ? Scalar.Red : Scalar.Gray,
                        $"brown plane ({centrePlane.X:0},{centrePlane.Y:0}){(inside ? "" : " OUT")}");
            } else {
               Cv2.PutText (frame, "no brown object", new Point (10, 25),
                            HersheyFonts.HersheySimplex, 0.7, Scalar.Red, 2);
            }

            // ---- 6a. manual click in camera -> plane ----
            if (camClick.HasValue) {
               Point2f mapped = Cv2.PerspectiveTransform (new[] { camClick.Value }, homography)[0];
               DrawDot (frame, camClick.Value, Scalar.Magenta, $"cam ({camClick.Value.X:0},{camClick.Value.Y:0})");
               DrawDot (warped, mapped, Scalar.Magenta, $"plane ({mapped.X:0},{mapped.Y:0})");
            }

            // ---- 6b. manual click in plane -> camera ----
            if (warpClick.HasValue) {
               Point2f back = Cv2.PerspectiveTransform (new[] { warpClick.Value }, inverse)[0];
               DrawDot (warped, warpClick.Value, Scalar.Cyan, $"plane ({warpClick.Value.X:0},{warpClick.Value.Y:0})");
               DrawDot (frame, back, Scalar.Cyan, $"cam ({back.X:0},{back.Y:0})");
            }

            Cv2.DrawMarker (frame, mid, Scalar.White, MarkerTypes.Cross, 20, 1);
            Cv2.ImShow ("Mask", mask);
         }

         Cv2.ImShow ("Camera", frame);
         Cv2.ImShow ("Warped", warped);

         int key = Cv2.WaitKey (1);
         if (key == 27) break;
         if (key == 'p' || key == 'P') {
            if (hsv.Empty ()) Cv2.CvtColor (frame, hsv, ColorConversionCodes.BGR2HSV);
            Vec3b c = hsv.At<Vec3b> (mid.Y, mid.X);
            Console.WriteLine ($"Centre pixel  H={c.Item0}  S={c.Item1}  V={c.Item2}");
         }
         if (key == 'r' || key == 'R') {
            lock (Lock) { SrcPts.Clear (); CamClick = null; WarpClick = null; }
            homography?.Dispose (); homography = null;
            inverse?.Dispose (); inverse = null;
            warped.SetTo (Scalar.Black);
            Console.WriteLine ("Reset. Click 4 corners again.");
         }
      }

      homography?.Dispose ();
      inverse?.Dispose ();
      Cv2.DestroyAllWindows ();
   }

   static Point ToPoint (Point2f p) => new Point ((int)Math.Round (p.X), (int)Math.Round (p.Y));

   static void DrawDot (Mat img, Point2f p, Scalar color, string label) {
      var pt = ToPoint (p);
      Cv2.Circle (img, pt, 6, color, -1);
      Cv2.PutText (img, label, pt + new Point (8, 18), HersheyFonts.HersheySimplex, 0.5, color, 1);
   }

   static void OnCameraMouse (MouseEventTypes ev, int x, int y, MouseEventFlags flags, IntPtr userData) {
      if (ev != MouseEventTypes.LButtonDown) return;
      lock (Lock) {
         if (SrcPts.Count < 4) {
            SrcPts.Add (new Point2f (x, y));
            Console.WriteLine ($"Corner {SrcPts.Count}: ({x}, {y})");
         } else {
            CamClick = new Point2f (x, y);
            Console.WriteLine ($"Camera click: ({x}, {y})");
         }
      }
   }

   static void OnWarpedMouse (MouseEventTypes ev, int x, int y, MouseEventFlags flags, IntPtr userData) {
      if (ev != MouseEventTypes.LButtonDown) return;
      lock (Lock) {
         WarpClick = new Point2f (x, y);
         Console.WriteLine ($"Plane click: ({x}, {y})");
      }
   }
}
