using System;
using System.Collections.Generic;
using AirSketch.Sim.City;
using AirSketch.Sim.Core;
using AirSketch.Sim.Scoring;

namespace AirSketch.Sim.Pathing
{
    /// <summary>
    /// Single-drone turn-aware A* path planner over a 1-cell grid.
    /// State is (x, y, heading) with 8 compass headings (plus an initial unoriented start state).
    /// Step cost = distance * windFactor + turnPenalty + clearanceCost.
    /// </summary>
    public static class AStar
    {
        private const int HeadingCount = 8;
        private const int StartHeading = 8;
        private const int StateStride = 9; // 8 headings + StartHeading
        private const float Sqrt2 = 1.41421356f;

        private static readonly int[] Dx = { 1, 1, 0, -1, -1, -1, 0, 1 };
        private static readonly int[] Dy = { 0, 1, 1, 1, 0, -1, -1, -1 };
        private static readonly float[] StepDist = { 1f, Sqrt2, 1f, Sqrt2, 1f, Sqrt2, 1f, Sqrt2 };
        private static readonly Vec2[] DirVec =
        {
            new Vec2(1f, 0f),
            new Vec2(1f / Sqrt2, 1f / Sqrt2),
            new Vec2(0f, 1f),
            new Vec2(-1f / Sqrt2, 1f / Sqrt2),
            new Vec2(-1f, 0f),
            new Vec2(-1f / Sqrt2, -1f / Sqrt2),
            new Vec2(0f, -1f),
            new Vec2(1f / Sqrt2, -1f / Sqrt2),
        };

        /// <summary>
        /// Finds a collision-free path from <paramref name="start"/> to <paramref name="goal"/>
        /// respecting <paramref name="safetyMargin"/>. Returns null if no valid path exists.
        /// </summary>
        public static List<Vec2> FindPath(
            CityData city,
            HazardGrid grid,
            Vec2 start,
            Vec2 goal,
            PhysicsConfig physics,
            float safetyMargin = 0.4f,
            float clearanceWeight = 0.5f)
        {
            if (city == null) throw new ArgumentNullException(nameof(city));
            if (grid == null) throw new ArgumentNullException(nameof(grid));
            if (physics == null) throw new ArgumentNullException(nameof(physics));

            int width = city.MapSize.X;
            int height = city.MapSize.Y;
            if (width <= 0 || height <= 0)
                return null;

            if (grid.IsBlocked(start, safetyMargin) || grid.IsBlocked(goal, safetyMargin))
                return null;

            int startX = ClampInt((int)MathF.Floor(start.X), 0, width - 1);
            int startY = ClampInt((int)MathF.Floor(start.Y), 0, height - 1);
            int goalX = ClampInt((int)MathF.Floor(goal.X), 0, width - 1);
            int goalY = ClampInt((int)MathF.Floor(goal.Y), 0, height - 1);

            if (startX == goalX && startY == goalY)
            {
                if (grid.SegmentIntersectsHazard(start, goal, safetyMargin))
                    return null;
                return new List<Vec2> { start, goal };
            }

            Vec2 windDir = city.WindDirection.LengthSq > 1e-10f
                ? city.WindDirection.Normalized
                : Vec2.Zero;
            bool hasWind = city.WindStrength > 0f && windDir.LengthSq > 0f;
            float nearRange = safetyMargin + physics.NearMissSafeMargin;
            Vec2 goalCenter = new GridPos(goalX, goalY).Centre;

            int totalStates = width * height * StateStride;
            var gScore = new float[totalStates];
            var parent = new int[totalStates];
            var closed = new bool[totalStates];

            for (int i = 0; i < totalStates; i++)
            {
                gScore[i] = float.PositiveInfinity;
                parent[i] = -1;
            }

            int startState = EncodeState(startX, startY, StartHeading, width);
            gScore[startState] = 0f;

            var open = new MinHeap(256);
            float hStart = Vec2.Distance(new GridPos(startX, startY).Centre, goalCenter) * physics.WindFactorMin;
            open.Push(startState, hStart);

            int foundGoalState = -1;

            while (open.Count > 0)
            {
                int currState = open.Pop();
                if (closed[currState])
                    continue;
                closed[currState] = true;

                DecodeState(currState, width, out int cx, out int cy, out int cHeading);
                if (cx == goalX && cy == goalY)
                {
                    foundGoalState = currState;
                    break;
                }

                Vec2 currCenter = new GridPos(cx, cy).Centre;
                float currG = gScore[currState];

                for (int dir = 0; dir < HeadingCount; dir++)
                {
                    int nx = cx + Dx[dir];
                    int ny = cy + Dy[dir];
                    if (nx < 0 || nx >= width || ny < 0 || ny >= height)
                        continue;

                    int nextState = EncodeState(nx, ny, dir, width);
                    if (closed[nextState])
                        continue;

                    Vec2 nextCenter = new GridPos(nx, ny).Centre;
                    if (grid.SegmentIntersectsHazard(currCenter, nextCenter, safetyMargin))
                        continue;

                    float windFactor = hasWind
                        ? physics.WindFactor(city.WindStrength, Vec2.Dot(DirVec[dir], windDir))
                        : 1f;

                    float turnPenalty = 0f;
                    if (cHeading != StartHeading)
                    {
                        float turnDeg = HeadingTurnDegrees(cHeading, dir);
                        if (turnDeg > physics.TurnThresholdDeg)
                            turnPenalty = physics.TurnEnergy(turnDeg);
                    }

                    float clearanceCost = 0f;
                    if (clearanceWeight > 0f && nearRange > 0f)
                    {
                        float distToHazard = grid.DistanceToNearestHazard(nextCenter);
                        if (distToHazard < nearRange)
                            clearanceCost = clearanceWeight * (1f - distToHazard / nearRange);
                    }

                    float tentativeG = currG + StepDist[dir] * windFactor + turnPenalty + clearanceCost;
                    if (tentativeG < gScore[nextState])
                    {
                        gScore[nextState] = tentativeG;
                        parent[nextState] = currState;
                        float h = Vec2.Distance(nextCenter, goalCenter) * physics.WindFactorMin;
                        open.Push(nextState, tentativeG + h);
                    }
                }
            }

            if (foundGoalState < 0)
                return null;

            return ReconstructPath(foundGoalState, parent, width, start, goal);
        }

        private static List<Vec2> ReconstructPath(
            int goalState,
            int[] parent,
            int width,
            Vec2 start,
            Vec2 goal)
        {
            var reversed = new List<Vec2>(64);
            int s = goalState;
            while (s >= 0)
            {
                DecodeState(s, width, out int x, out int y, out _);
                reversed.Add(new GridPos(x, y).Centre);
                s = parent[s];
            }

            reversed.Reverse();

            // Anchor endpoints to exact start/goal positions.
            if (reversed.Count > 0)
            {
                reversed[0] = start;
                reversed[reversed.Count - 1] = goal;
            }

            return reversed;
        }

        private static float HeadingTurnDegrees(int h0, int h1)
        {
            int diff = Math.Abs(h0 - h1);
            if (diff > 4) diff = 8 - diff;
            return diff * 45f;
        }

        private static int EncodeState(int x, int y, int heading, int width)
            => (y * width + x) * StateStride + heading;

        private static void DecodeState(int state, int width, out int x, out int y, out int heading)
        {
            heading = state % StateStride;
            int cell = state / StateStride;
            x = cell % width;
            y = cell / width;
        }

        private static int ClampInt(int v, int min, int max)
            => v < min ? min : v > max ? max : v;

        private sealed class MinHeap
        {
            private int[] _states;
            private float[] _priorities;
            private int _count;

            public MinHeap(int capacity)
            {
                _states = new int[capacity];
                _priorities = new float[capacity];
            }

            public int Count => _count;

            public void Push(int state, float priority)
            {
                if (_count == _states.Length)
                {
                    int nextCap = _states.Length * 2;
                    Array.Resize(ref _states, nextCap);
                    Array.Resize(ref _priorities, nextCap);
                }

                int i = _count++;
                while (i > 0)
                {
                    int p = (i - 1) >> 1;
                    if (_priorities[p] <= priority)
                        break;
                    _states[i] = _states[p];
                    _priorities[i] = _priorities[p];
                    i = p;
                }

                _states[i] = state;
                _priorities[i] = priority;
            }

            public int Pop()
            {
                int top = _states[0];
                int last = --_count;
                if (last > 0)
                {
                    int state = _states[last];
                    float priority = _priorities[last];
                    int i = 0;
                    int half = last >> 1;
                    while (i < half)
                    {
                        int left = (i << 1) + 1;
                        int right = left + 1;
                        int best = (right < last && _priorities[right] < _priorities[left]) ? right : left;
                        if (priority <= _priorities[best])
                            break;
                        _states[i] = _states[best];
                        _priorities[i] = _priorities[best];
                        i = best;
                    }

                    _states[i] = state;
                    _priorities[i] = priority;
                }

                return top;
            }
        }
    }
}
