using System;
using System.Collections.Generic;
using System.Drawing;

namespace LiteFence
{
    public static class BoxBoundsSolver
    {
        public static bool IntersectsAny(Rectangle rect, IList<Rectangle> others)
        {
            if (others == null) return false;
            for (int i = 0; i < others.Count; i++)
            {
                if (rect.IntersectsWith(others[i]))
                {
                    return true;
                }
            }
            return false;
        }

        public static Rectangle SnapAndResolveMove(
            Rectangle proposed,
            Rectangle fallback,
            IList<Rectangle> others,
            Rectangle[] workingAreas,
            int snapDist,
            bool snapEnabled,
            bool allowOverlap)
        {
            int w = proposed.Width;
            int h = proposed.Height;
            int x = proposed.Left;
            int y = proposed.Top;

            if (snapEnabled && snapDist > 0)
            {
                int bestDx = 0;
                int bestDistX = snapDist + 1;

                if (workingAreas != null)
                {
                    for (int i = 0; i < workingAreas.Length; i++)
                    {
                        Rectangle wa = workingAreas[i];
                        if (y + h >= wa.Top - snapDist && y <= wa.Bottom + snapDist)
                        {
                            ConsiderDelta(wa.Left - x, ref bestDx, ref bestDistX);
                            ConsiderDelta(wa.Right - (x + w), ref bestDx, ref bestDistX);
                        }
                    }
                }

                if (others != null)
                {
                    for (int i = 0; i < others.Count; i++)
                    {
                        Rectangle o = others[i];
                        bool vertNear = (y + h >= o.Top - snapDist && y <= o.Bottom + snapDist);
                        if (vertNear)
                        {
                            ConsiderDelta(o.Right - x, ref bestDx, ref bestDistX);
                            ConsiderDelta(o.Left - (x + w), ref bestDx, ref bestDistX);
                        }
                        ConsiderDelta(o.Left - x, ref bestDx, ref bestDistX);
                        ConsiderDelta(o.Right - (x + w), ref bestDx, ref bestDistX);
                    }
                }

                if (bestDistX <= snapDist)
                {
                    x += bestDx;
                }

                int bestDy = 0;
                int bestDistY = snapDist + 1;

                if (workingAreas != null)
                {
                    for (int i = 0; i < workingAreas.Length; i++)
                    {
                        Rectangle wa = workingAreas[i];
                        if (x + w >= wa.Left - snapDist && x <= wa.Right + snapDist)
                        {
                            ConsiderDelta(wa.Top - y, ref bestDy, ref bestDistY);
                            ConsiderDelta(wa.Bottom - (y + h), ref bestDy, ref bestDistY);
                        }
                    }
                }

                if (others != null)
                {
                    for (int i = 0; i < others.Count; i++)
                    {
                        Rectangle o = others[i];
                        bool horizNear = (x + w >= o.Left - snapDist && x <= o.Right + snapDist);
                        if (horizNear)
                        {
                            ConsiderDelta(o.Bottom - y, ref bestDy, ref bestDistY);
                            ConsiderDelta(o.Top - (y + h), ref bestDy, ref bestDistY);
                        }
                        ConsiderDelta(o.Top - y, ref bestDy, ref bestDistY);
                        ConsiderDelta(o.Bottom - (y + h), ref bestDy, ref bestDistY);
                    }
                }

                if (bestDistY <= snapDist)
                {
                    y += bestDy;
                }
            }

            Rectangle result = new Rectangle(x, y, w, h);

            if (!allowOverlap && others != null && others.Count > 0)
            {
                result = PushOutOfOverlaps(result, proposed, fallback, others, workingAreas);
            }

            return result;
        }

        private static Rectangle PushOutOfOverlaps(
            Rectangle current,
            Rectangle rawProposed,
            Rectangle fallback,
            IList<Rectangle> others,
            Rectangle[] workingAreas)
        {
            Rectangle r = current;
            for (int pass = 0; pass < 6; pass++)
            {
                int worstIdx = -1;
                int worstArea = 0;
                for (int i = 0; i < others.Count; i++)
                {
                    Rectangle inter = Rectangle.Intersect(r, others[i]);
                    if (!inter.IsEmpty && inter.Width > 0 && inter.Height > 0)
                    {
                        int area = inter.Width * inter.Height;
                        if (area > worstArea)
                        {
                            worstArea = area;
                            worstIdx = i;
                        }
                    }
                }

                if (worstIdx < 0)
                {
                    return r;
                }

                Rectangle o = others[worstIdx];
                Rectangle[] candidates = new Rectangle[]
                {
                    new Rectangle(o.Left - r.Width, r.Top, r.Width, r.Height),
                    new Rectangle(o.Right, r.Top, r.Width, r.Height),
                    new Rectangle(r.Left, o.Top - r.Height, r.Width, r.Height),
                    new Rectangle(r.Left, o.Bottom, r.Width, r.Height)
                };

                Rectangle bestCand = Rectangle.Empty;
                int bestHits = int.MaxValue;
                bool bestInScreen = false;
                double bestScore = double.MaxValue;

                for (int c = 0; c < candidates.Length; c++)
                {
                    Rectangle cand = candidates[c];
                    int hits = CountIntersections(cand, others);
                    bool inScreen = IsInsideAnyWorkingArea(cand, workingAreas);
                    double dist = DistanceSq(cand.Left, cand.Top, rawProposed.Left, rawProposed.Top);

                    bool better = false;
                    if (hits < bestHits)
                    {
                        better = true;
                    }
                    else if (hits == bestHits)
                    {
                        if (inScreen && !bestInScreen)
                        {
                            better = true;
                        }
                        else if (inScreen == bestInScreen && dist < bestScore)
                        {
                            better = true;
                        }
                    }

                    if (better)
                    {
                        bestHits = hits;
                        bestInScreen = inScreen;
                        bestScore = dist;
                        bestCand = cand;
                    }
                }

                if (bestCand.IsEmpty)
                {
                    break;
                }
                r = bestCand;
            }

            if (IntersectsAny(r, others))
            {
                return !IntersectsAny(fallback, others) ? fallback : r;
            }
            return r;
        }

        public static Rectangle SnapAndResolveResize(
            Rectangle proposed,
            Rectangle fallback,
            int wmszEdge,
            IList<Rectangle> others,
            Rectangle[] workingAreas,
            int minW,
            int minH,
            int snapDist,
            bool snapEnabled,
            bool allowOverlap)
        {
            bool resizeLeft = (wmszEdge == NativeMethods.WMSZ_LEFT || wmszEdge == NativeMethods.WMSZ_TOPLEFT || wmszEdge == NativeMethods.WMSZ_BOTTOMLEFT);
            bool resizeRight = (wmszEdge == NativeMethods.WMSZ_RIGHT || wmszEdge == NativeMethods.WMSZ_TOPRIGHT || wmszEdge == NativeMethods.WMSZ_BOTTOMRIGHT);
            bool resizeTop = (wmszEdge == NativeMethods.WMSZ_TOP || wmszEdge == NativeMethods.WMSZ_TOPLEFT || wmszEdge == NativeMethods.WMSZ_TOPRIGHT);
            bool resizeBottom = (wmszEdge == NativeMethods.WMSZ_BOTTOM || wmszEdge == NativeMethods.WMSZ_BOTTOMLEFT || wmszEdge == NativeMethods.WMSZ_BOTTOMRIGHT);

            int l = proposed.Left;
            int t = proposed.Top;
            int r = proposed.Right;
            int b = proposed.Bottom;

            if (snapEnabled && snapDist > 0)
            {
                if (resizeLeft)
                {
                    int snapped = SnapEdge(l, true, t, b, others, workingAreas, snapDist);
                    if (r - snapped >= minW) l = snapped;
                }
                if (resizeRight)
                {
                    int snapped = SnapEdge(r, true, t, b, others, workingAreas, snapDist);
                    if (snapped - l >= minW) r = snapped;
                }
                if (resizeTop)
                {
                    int snapped = SnapEdge(t, false, l, r, others, workingAreas, snapDist);
                    if (b - snapped >= minH) t = snapped;
                }
                if (resizeBottom)
                {
                    int snapped = SnapEdge(b, false, l, r, others, workingAreas, snapDist);
                    if (snapped - t >= minH) b = snapped;
                }
            }

            if (!allowOverlap && others != null && others.Count > 0)
            {
                for (int pass = 0; pass < 3; pass++)
                {
                    bool changed = false;
                    Rectangle cur = Rectangle.FromLTRB(l, t, r, b);
                    for (int i = 0; i < others.Count; i++)
                    {
                        Rectangle o = others[i];
                        if (!cur.IntersectsWith(o)) continue;

                        int penR = (resizeRight && fallback.Right <= o.Left && r > o.Left) ? (r - o.Left) : int.MaxValue;
                        int penL = (resizeLeft && fallback.Left >= o.Right && l < o.Right) ? (o.Right - l) : int.MaxValue;
                        int penB = (resizeBottom && fallback.Bottom <= o.Top && b > o.Top) ? (b - o.Top) : int.MaxValue;
                        int penT = (resizeTop && fallback.Top >= o.Bottom && t < o.Bottom) ? (o.Bottom - t) : int.MaxValue;

                        int minPen = Math.Min(Math.Min(penR, penL), Math.Min(penB, penT));
                        if (minPen < int.MaxValue)
                        {
                            if (minPen == penR) r = o.Left;
                            else if (minPen == penL) l = o.Right;
                            else if (minPen == penB) b = o.Top;
                            else t = o.Bottom;
                            changed = true;
                            cur = Rectangle.FromLTRB(l, t, r, b);
                        }
                    }
                    if (!changed) break;
                }

                if (r - l < minW)
                {
                    l = fallback.Left;
                    r = fallback.Right;
                }
                if (b - t < minH)
                {
                    t = fallback.Top;
                    b = fallback.Bottom;
                }

                Rectangle finalRect = Rectangle.FromLTRB(l, t, r, b);
                if (IntersectsAny(finalRect, others) && !IntersectsAny(fallback, others))
                {
                    return fallback;
                }
                return finalRect;
            }

            if (r - l < minW)
            {
                if (resizeLeft) l = r - minW; else r = l + minW;
            }
            if (b - t < minH)
            {
                if (resizeTop) t = b - minH; else b = t + minH;
            }
            return Rectangle.FromLTRB(l, t, r, b);
        }

        public static Point FindFreeLocation(Size size, IList<Rectangle> others, Rectangle workingArea, int preferredX, int preferredY)
        {
            Rectangle preferred = new Rectangle(
                Math.Max(workingArea.Left + 12, Math.Min(workingArea.Right - size.Width - 12, preferredX)),
                Math.Max(workingArea.Top + 12, Math.Min(workingArea.Bottom - size.Height - 12, preferredY)),
                size.Width,
                size.Height);

            if (!IntersectsAny(preferred, others))
            {
                return preferred.Location;
            }

            // Try adjacent to existing boxes first
            if (others != null)
            {
                for (int i = 0; i < others.Count; i++)
                {
                    Rectangle o = others[i];
                    Point[] spots = new Point[]
                    {
                        new Point(o.Left - size.Width, o.Top),
                        new Point(o.Right, o.Top),
                        new Point(o.Left, o.Bottom),
                        new Point(o.Left, o.Top - size.Height)
                    };
                    for (int s = 0; s < spots.Length; s++)
                    {
                        Rectangle cand = new Rectangle(spots[s], size);
                        if (workingArea.Contains(cand) && !IntersectsAny(cand, others))
                        {
                            return cand.Location;
                        }
                    }
                }
            }

            // Scan working area in steps
            for (int y = workingArea.Top + 16; y + size.Height <= workingArea.Bottom - 12; y += 28)
            {
                for (int x = workingArea.Left + 16; x + size.Width <= workingArea.Right - 12; x += 28)
                {
                    Rectangle cand = new Rectangle(x, y, size.Width, size.Height);
                    if (!IntersectsAny(cand, others))
                    {
                        return cand.Location;
                    }
                }
            }

            return preferred.Location;
        }

        private static int SnapEdge(
            int edgeVal,
            bool isVerticalEdge,
            int spanStart,
            int spanEnd,
            IList<Rectangle> others,
            Rectangle[] workingAreas,
            int snapDist)
        {
            int bestDelta = 0;
            int bestAbs = snapDist + 1;

            if (workingAreas != null)
            {
                for (int i = 0; i < workingAreas.Length; i++)
                {
                    Rectangle wa = workingAreas[i];
                    if (isVerticalEdge)
                    {
                        if (spanEnd >= wa.Top - snapDist && spanStart <= wa.Bottom + snapDist)
                        {
                            ConsiderDelta(wa.Left - edgeVal, ref bestDelta, ref bestAbs);
                            ConsiderDelta(wa.Right - edgeVal, ref bestDelta, ref bestAbs);
                        }
                    }
                    else
                    {
                        if (spanEnd >= wa.Left - snapDist && spanStart <= wa.Right + snapDist)
                        {
                            ConsiderDelta(wa.Top - edgeVal, ref bestDelta, ref bestAbs);
                            ConsiderDelta(wa.Bottom - edgeVal, ref bestDelta, ref bestAbs);
                        }
                    }
                }
            }

            if (others != null)
            {
                for (int i = 0; i < others.Count; i++)
                {
                    Rectangle o = others[i];
                    if (isVerticalEdge)
                    {
                        ConsiderDelta(o.Left - edgeVal, ref bestDelta, ref bestAbs);
                        ConsiderDelta(o.Right - edgeVal, ref bestDelta, ref bestAbs);
                    }
                    else
                    {
                        ConsiderDelta(o.Top - edgeVal, ref bestDelta, ref bestAbs);
                        ConsiderDelta(o.Bottom - edgeVal, ref bestDelta, ref bestAbs);
                    }
                }
            }

            return bestAbs <= snapDist ? (edgeVal + bestDelta) : edgeVal;
        }

        private static void ConsiderDelta(int delta, ref int bestDelta, ref int bestAbs)
        {
            int abs = Math.Abs(delta);
            if (abs < bestAbs)
            {
                bestAbs = abs;
                bestDelta = delta;
            }
        }

        private static int CountIntersections(Rectangle rect, IList<Rectangle> others)
        {
            int count = 0;
            for (int i = 0; i < others.Count; i++)
            {
                if (rect.IntersectsWith(others[i])) count++;
            }
            return count;
        }

        private static bool IsInsideAnyWorkingArea(Rectangle rect, Rectangle[] workingAreas)
        {
            if (workingAreas == null || workingAreas.Length == 0) return true;
            for (int i = 0; i < workingAreas.Length; i++)
            {
                if (workingAreas[i].Contains(rect)) return true;
            }
            return false;
        }

        private static double DistanceSq(int x1, int y1, int x2, int y2)
        {
            double dx = x1 - x2;
            double dy = y1 - y2;
            return dx * dx + dy * dy;
        }
    }
}
