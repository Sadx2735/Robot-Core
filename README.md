# Robot-Core

A collection of experiments for tracking a sheet.

## Experiments

| Experiment | Description |
|---|---|
| [SheetTracking/YellowColorTracker.cs](SheetTracking/YellowColorTracker.cs) | Tracks a yellow sheet from a webcam feed using HSV color masking (OpenCvSharp). Output: [Results/Output1.png](SheetTracking/Results/Output1.png) |
| [SheetTracking/Homography.cs](SheetTracking/Homography.cs) | Click the sheet's 4 corners to build a homography; warps the live feed to a flat view and maps clicks both ways. Math: [LA1.1](https://github.com/Sadx2735/MathBase/blob/main/LA/LA1.1.md). Output: [Results/Homography.png](SheetTracking/Results/Homography.png) |
