using System.Globalization;
using System.IO;
using System.Text;

namespace AirSketch.Tools.MapGen
{
    public static class SvgPreviewWriter
    {
        public static void Write(string path, RealMapDocument map)
        {
            double width = map.SizeMeters.Width;
            double height = map.SizeMeters.Height;
            var svg = new StringBuilder();
            svg.Append("<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"800\" height=\"1440\" viewBox=\"");
            svg.Append(Format(-width * 0.5d)).Append(' ')
                .Append(Format(-height * 0.5d)).Append(' ')
                .Append(Format(width)).Append(' ')
                .Append(Format(height)).Append("\">");
            svg.Append("<rect x=\"").Append(Format(-width * 0.5d))
                .Append("\" y=\"").Append(Format(-height * 0.5d))
                .Append("\" width=\"").Append(Format(width))
                .Append("\" height=\"").Append(Format(height))
                .Append("\" fill=\"#f5f3ed\"/>");
            svg.Append("<g transform=\"scale(1,-1)\">");

            AppendShapes(svg, map.Parks, "#a9d8a1", "#76ae6d", 0.6d);
            AppendShapes(svg, map.Water, "#87c9e8", "#4b9fc5", 0.7d);
            for (int i = 0; i < map.Roads.Count; i++)
            {
                RoadFeature road = map.Roads[i];
                svg.Append("<polyline fill=\"none\" stroke=\"#d5b68c\" stroke-width=\"")
                    .Append(Format(road.WidthMeters))
                    .Append("\" stroke-linecap=\"round\" stroke-linejoin=\"round\" points=\"");
                AppendPoints(svg, road.Points);
                svg.Append("\"/>");
            }

            for (int i = 0; i < map.Buildings.Count; i++)
            {
                svg.Append("<polygon fill=\"#78828d\" stroke=\"#ffffff\" stroke-width=\"0.7\" points=\"");
                AppendPoints(svg, map.Buildings[i].Ring);
                svg.Append("\"/>");
            }

            svg.Append("</g></svg>");
            File.WriteAllText(path, svg.ToString(), Encoding.UTF8);
        }

        private static void AppendShapes(
            StringBuilder svg,
            System.Collections.Generic.IReadOnlyList<ShapeFeature> features,
            string fill,
            string stroke,
            double strokeWidth)
        {
            for (int i = 0; i < features.Count; i++)
            {
                ShapeFeature feature = features[i];
                for (int p = 0; p < feature.Parts.Count; p++)
                {
                    bool polygon = feature.GeometryType == "polygon";
                    svg.Append(polygon ? "<polygon" : "<polyline");
                    svg.Append(" fill=\"").Append(polygon ? fill : "none")
                        .Append("\" stroke=\"").Append(stroke)
                        .Append("\" stroke-width=\"").Append(Format(strokeWidth))
                        .Append("\" points=\"");
                    AppendPoints(svg, feature.Parts[p]);
                    svg.Append("\"/>");
                }
            }
        }

        private static void AppendPoints(StringBuilder svg, System.Collections.Generic.IReadOnlyList<MapPoint> points)
        {
            for (int i = 0; i < points.Count; i++)
            {
                if (i > 0) svg.Append(' ');
                svg.Append(Format(points[i].X)).Append(',').Append(Format(points[i].Y));
            }
        }

        private static string Format(double value)
        {
            return value.ToString("0.##", CultureInfo.InvariantCulture);
        }
    }
}
