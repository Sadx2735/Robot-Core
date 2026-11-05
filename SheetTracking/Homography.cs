using System;
using System.Collections.Generic;
using OpenCvSharp;

// for math refer : https://github.com/Sadx2735/MathBase/blob/main/LA/LA1.1.md

class Program {
   static readonly object Lock = new ();
   static readonly List<Point2f> SrcPts = new ();   // the 4 corners clicked in the camera view
   static Point2f? CamClick = null;                // a click in the camera window (after setup)
   static Point2f? WarpClick = null;               // a click in the warped window (after setup)

   // Size of the "other plane". Use real-world units if you like (e.g. 210 x 297 for A4 in mm).
   const int W = 400;
   const int H = 600;

   static void Main () {
      using var capture = new VideoCapture (0);
      if (!capture.IsOpened ()) { Console.WriteLine ("Could not open camera"); return; }

      Console.WriteLine ("Click the 4 corners in this order: top-left, top-right, bottom-right, bottom-left.");
      Console.WriteLine ("Then click anywhere to see the matching point in the other plane.  R = reset,  Esc = quit.");

      // Where the 4 clicked corners should land in the flat plane
      Point2f[] dstPts =
      {
            new Point2f(0, 0),
            new Point2f(W, 0),
            new Point2f(W, H),
            new Point2f(0, H)
        };

      Cv2.NamedWindow ("Camera");
      Cv2.NamedWindow ("Warped");
      Cv2.SetMouseCallback ("Camera", OnCameraMouse);
      Cv2.SetMouseCallback ("Warped", OnWarpedMouse);

      Mat homography = null;   // camera -> plane
      Mat inverse = null;      // plane  -> camera

      using var frame = new Mat ();
      using var warped = new Mat (new Size (W, H), MatType.CV_8UC3, Scalar.Black);

      while (true) {
         capture.Read (frame);
         if (frame.Empty ()) break;

         Point2f[] pts;
         Point2f? camClick, warpClick;
         lock (Lock) { pts = SrcPts.ToArray (); camClick = CamClick; warpClick = WarpClick; }

         // ---- 1. draw the corners collected so far ----
         for (int i = 0; i < pts.Length; i++) {
            var p = new Point ((int)pts[i].X, (int)pts[i].Y);
            Cv2.Circle (frame, p, 6, Scalar.Yellow, -1);
            Cv2.PutText (frame, $"{i + 1} ({p.X},{p.Y})", p + new Point (8, -8),
                        HersheyFonts.HersheySimplex, 0.5, Scalar.Yellow, 1);
            if (i > 0)
               Cv2.Line (frame, new Point ((int)pts[i - 1].X, (int)pts[i - 1].Y), p, Scalar.Yellow, 2);
         }
         if (pts.Length == 4)
            Cv2.Line (frame, new Point ((int)pts[3].X, (int)pts[3].Y),
                            new Point ((int)pts[0].X, (int)pts[0].Y), Scalar.Yellow, 2);

         // ---- 2. once we have 4 points, build the homography (only once) ----
         if (pts.Length == 4 && homography == null) {
            homography = Cv2.GetPerspectiveTransform (pts, dstPts);   // 3x3
            inverse = homography.Inv ();
            Console.WriteLine ("Homography (camera -> plane):");
            Console.WriteLine (Cv2.Format (homography));
         }

         if (homography == null) {
            Cv2.PutText (frame, $"Click corner {pts.Length + 1} of 4", new Point (10, 25),
                        HersheyFonts.HersheySimplex, 0.7, Scalar.Red, 2);
         } else {
            // ---- 3. warp the live frame into the flat plane ----
            Cv2.WarpPerspective (frame, warped, homography, new Size (W, H));

            // ---- 4a. click in camera  ->  point in plane ----
            if (camClick.HasValue) {
               Point2f mapped = Cv2.PerspectiveTransform (new[] { camClick.Value }, homography)[0];
               DrawDot (frame, camClick.Value, Scalar.Red, $"cam ({camClick.Value.X:0},{camClick.Value.Y:0})");
               DrawDot (warped, mapped, Scalar.Red, $"plane ({mapped.X:0},{mapped.Y:0})");
            }

            // ---- 4b. click in plane  ->  point in camera ----
            if (warpClick.HasValue) {
               Point2f back = Cv2.PerspectiveTransform (new[] { warpClick.Value }, inverse)[0];
               DrawDot (warped, warpClick.Value, Scalar.Cyan, $"plane ({warpClick.Value.X:0},{warpClick.Value.Y:0})");
               DrawDot (frame, back, Scalar.Cyan, $"cam ({back.X:0},{back.Y:0})");
            }
         }

         Cv2.ImShow ("Camera", frame);
         Cv2.ImShow ("Warped", warped);

         int key = Cv2.WaitKey (1);
         if (key == 27) break;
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

   static void DrawDot (Mat img, Point2f p, Scalar color, string label) {
      var pt = new Point ((int)Math.Round (p.X), (int)Math.Round (p.Y));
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
