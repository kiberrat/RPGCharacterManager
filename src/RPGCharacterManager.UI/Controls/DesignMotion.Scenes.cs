using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using static RPGCharacterManager.UI.Controls.DesignBackdrop;

namespace RPGCharacterManager.UI.Controls;

/// <summary>
/// Сценки дизайнов: стекающая лава, кружка пива, сова, паук, котёл.
///
/// Предметы стоят у правого и нижнего краёв: там реже всего лежит текст,
/// а карточки и плитки непрозрачны и закрывают сценку собой.
/// </summary>
public sealed partial class DesignMotion
{
    /// <summary>Нижняя граница полосы вкладок: отсюда свисают капли и сосульки, но не ниже первой строки раздела.</summary>
    private const double CeilingY = 54;

    // Лава течёт по кромке под вкладками, тянется каплями и падает двумя потоками.
    private void DrawLavaFalls(DrawingContext context, double width, double height)
    {
        Stream(context, width - 74, 34, height, 0.3);
        Stream(context, 0, 8, height, 1.9);

        var seam = new StreamGeometry();

        using (var draw = seam.Open())
        {
            draw.BeginFigure(new Point(0, CeilingY - 3), true);
            draw.LineTo(new Point(width, CeilingY - 3));

            const double step = 46;

            for (var (x, i) = (width, 0); x > -step; x -= step, i++)
            {
                // Потёк растёт, отпускает каплю и подтягивается обратно.
                var p = _particles[i % _particles.Length];
                var cycle = DripCycle(p);
                var length = 3 + ((4 + (p.Size * 7)) * (cycle < 0.7 ? cycle / 0.7 : 1 - ((cycle - 0.7) / 0.3)));
                var middle = x - (step / 2);
                draw.LineTo(new Point(x, CeilingY + 1.5));
                draw.CubicBezierTo(new Point(middle + 9, CeilingY + 2), new Point(middle + 5, CeilingY + length), new Point(middle, CeilingY + length));
                draw.CubicBezierTo(new Point(middle - 5, CeilingY + length), new Point(middle - 9, CeilingY + 2), new Point(x - step, CeilingY + 1.5));
            }

            draw.EndFigure(true);
        }

        context.DrawGeometry(Solid("#FF5A10", 0.95), Line("#FF4A0C", 0.25, 5), seam);
        context.DrawLine(Line("#FFC45A", 0.7, 1.6), new Point(0, CeilingY - 2), new Point(width, CeilingY - 2));

        for (var (x, i) = (width, 0); x > 0; x -= 46, i++)
        {
            var p = _particles[i % _particles.Length];
            var cycle = DripCycle(p);

            // Падают не все капли: сплошной дождь мешал бы читать.
            if (cycle > 0.7 && p.X > 0.55)
            {
                var fall = (cycle - 0.7) / 0.3;
                var y = CeilingY + 7 + (p.Size * 7) + (fall * fall * height);
                context.DrawEllipse(Solid("#FF7A24", 0.8 * (1 - (fall * 0.6))), null, new Point(x - 23, y), 2.6, 4.2);
            }
        }
    }

    private double DripCycle(Particle p) => Fraction((_time * (0.05 + (p.Speed * 0.07))) + p.Phase);

    private void Stream(DrawingContext context, double x, double thickness, double height, double seed)
    {
        var body = new StreamGeometry();

        using (var draw = body.Open())
        {
            draw.BeginFigure(new Point(x, CeilingY), true);

            for (var y = CeilingY; y <= height; y += 24)
            {
                draw.LineTo(new Point(x + (Math.Sin((y / 60) - (_time * 1.1) + seed) * thickness * 0.07), y));
            }

            for (var y = height; y >= CeilingY; y -= 24)
            {
                draw.LineTo(new Point(x + thickness + (Math.Sin((y / 47) - (_time * 1.3) + seed) * thickness * 0.08), y));
            }

            draw.EndFigure(true);
        }

        context.DrawGeometry(Solid("#D93E08", 0.95), Line("#FF4A0C", 0.16, thickness * 0.55), body);

        // Светлые и остывшие полосы скользят вниз: по ним видно, что поток движется.
        for (var i = 0; i < 12; i++)
        {
            var p = _particles[i];
            var travel = Fraction((_time * (0.07 + (p.Speed * 0.05))) + p.Phase);
            var length = 34 + (p.Size * 80);
            var top = CeilingY + (travel * (height - CeilingY + length)) - length;
            var from = Math.Max(CeilingY, top);
            var to = Math.Min(height, top + length);

            if (to > from)
            {
                var line = x + (thickness * (0.14 + (p.X * 0.72)));
                context.DrawLine(
                    Line(i % 4 == 0 ? "#7A1C05" : i % 3 == 0 ? "#FFD27A" : "#FF8A2A", 0.8, Math.Max(1.4, thickness * 0.1)),
                    new Point(line, from),
                    new Point(line, to));
            }
        }

        Glow(context, x + (thickness / 2), height - 6, thickness * 2.4, "#FFC45A", 0.5 * Flicker(seed, 0.2));
    }

    // Стойка, полная кружка и свеча; над ними покачивается фонарь.
    private void DrawTavernTable(DrawingContext context, double width, double height)
    {
        var table = height - 34;
        DrawLantern(context, width * 0.86);

        context.FillRectangle(Solid("#5A3A1C", 1), new Rect(0, table, width, 34));
        context.FillRectangle(Solid("#8A5E30", 1), new Rect(0, table, width, 4));
        context.FillRectangle(Solid("#1A0F06", 0.55), new Rect(0, table + 13, width, 2));

        DrawMug(context, width - 176, table);
        DrawCandle(context, width - 218, table);
        DrawCandle(context, 34, table);
    }

    private void DrawLantern(DrawingContext context, double x)
    {
        var swing = Math.Sin(_time * 0.9) * 0.07;

        using (context.PushTransform(Matrix.CreateRotation(swing) * Matrix.CreateTranslation(x, 0)))
        {
            const double y = 74;
            Glow(context, 0, y + 20, 150, "#FFB84D", 0.30 * Flicker(2.2, 0.14));
            context.DrawLine(Line("#0A0603", 0.9, 2.4), new Point(0, 0), new Point(0, y - 8));
            context.DrawGeometry(Solid("#1A0F08", 1), null, Polygon(new(-15, y), new(-7, y - 10), new(7, y - 10), new(15, y)));
            context.FillRectangle(Solid("#FFB84D", 0.6), new Rect(-12, y, 24, 34));
            context.DrawGeometry(Solid("#FFF0C0", 0.95), null, Flame(0, y + 28, 5, 18 * Flicker(2.2, 0.16), Math.Sin(_time * 3) * 1.6));
            context.DrawRectangle(null, Line("#1A0F08", 1, 2.6), new Rect(-12, y, 24, 34));
            context.FillRectangle(Solid("#1A0F08", 1), new Rect(-15, y + 34, 30, 5));
        }
    }

    private void DrawMug(DrawingContext context, double x, double table)
    {
        const double mugWidth = 92;
        const double mugHeight = 112;
        var top = table - mugHeight;

        // Ручка.
        context.DrawRectangle(null, Line("#B98A4A", 0.95, 10), new Rect(x + mugWidth - 6, top + 24, 34, 58), 16, 16);

        // Стекло и пиво.
        context.DrawRectangle(Solid("#F2A51E", 0.96), null, new Rect(x, top, mugWidth, mugHeight), 7, 7);
        context.DrawRectangle(Solid("#B8690C", 0.5), null, new Rect(x + (mugWidth * 0.68), top, mugWidth * 0.32, mugHeight), 7, 7);

        foreach (var p in _particles.AsSpan(0, 22))
        {
            var rise = Fraction((_time * (0.14 + (p.Speed * 0.16))) + p.Phase);
            var bubbleX = x + 9 + (p.X * (mugWidth - 18)) + (Math.Sin((_time * 2) + (p.Phase * 20)) * 1.6);
            Dot(context, bubbleX, table - 8 - (rise * (mugHeight - 22)), 1.1 + (p.Size * 1.9), "#FFF3C4", 0.75);
        }

        // Обручи и блик.
        context.FillRectangle(Solid("#6E4A20", 0.95), new Rect(x - 2, top + 22, mugWidth + 4, 7));
        context.FillRectangle(Solid("#6E4A20", 0.95), new Rect(x - 2, table - 19, mugWidth + 4, 7));
        context.DrawRectangle(Solid("#FFFFFF", 0.26), null, new Rect(x + 9, top + 34, 7, mugHeight - 60), 3, 3);

        // Потёки пены ползут по стенке, дотягиваются до низа и начинаются заново.
        for (var i = 0; i < 3; i++)
        {
            var p = _particles[30 + i];
            var cycle = Fraction((_time * (0.045 + (p.Speed * 0.03))) + p.Phase);
            var length = Math.Min(1, cycle * 1.5) * (44 + (p.Size * 46));
            var fade = cycle > 0.8 ? (1 - cycle) / 0.2 : 1;
            var drip = x + 14 + (i * 31);
            context.DrawRectangle(Solid("#FFF6DE", 0.95 * fade), null, new Rect(drip - 4, top, 8, length), 4, 4);
            Dot(context, drip, top + length, 5.2, "#FFF6DE", 0.95 * fade);
        }

        // Шапка пены дышит.
        for (var i = 0; i < 9; i++)
        {
            var p = _particles[36 + i];
            var bob = Math.Sin((_time * (0.7 + (p.Speed * 0.6))) + (p.Phase * 12));
            Dot(context, x + (i * mugWidth / 8), top - 3 + (bob * 1.8), 12 + (p.Size * 4) + bob, i % 2 == 0 ? "#FFF6DE" : "#FFFBF0", 1);
        }

        for (var i = 0; i < 5; i++)
        {
            var bob = Math.Sin((_time * 0.8) + (i * 1.9));
            Dot(context, x + 14 + (i * 16), top - 14 + (bob * 1.6), 11 + bob, "#FFFFFF", 0.95);
        }
    }

    private void DrawCandle(DrawingContext context, double x, double table)
    {
        var light = Flicker(x * 0.013, 0.2);
        Glow(context, x, table - 46, 96, "#FFB84D", 0.30 * light);
        context.DrawRectangle(Solid("#EAD9B4", 1), null, new Rect(x - 7, table - 34, 14, 34), 3, 3);
        context.DrawRectangle(Solid("#F8EDD2", 1), null, new Rect(x - 7, table - 34, 5, 19), 2, 2);
        context.DrawGeometry(Solid("#FF9A2A", 0.95), null, Flame(x, table - 38, 5, 19 * light, Math.Sin((_time * 2.7) + x) * 2));
        context.DrawGeometry(Solid("#FFF0B0", 1), null, Flame(x, table - 38, 2.6, 11 * light, Math.Sin((_time * 2.7) + x)));
    }

    // Сова на ветке: моргает и время от времени поворачивает голову.
    private void DrawOwl(DrawingContext context, double width, double height)
    {
        var y = height * 0.5;
        var x = width - 78;
        const string bark = "#0A130D";

        context.DrawGeometry(Solid(bark, 1), null, Polygon(
            new(width, y + 38), new(width - 90, y + 47), new(width - 168, y + 40), new(width - 90, y + 55), new(width, y + 60)));

        for (var i = 0; i < 6; i++)
        {
            var sway = Math.Sin((_time * 0.8) + i) * 0.12;

            using (context.PushTransform(Matrix.CreateRotation(0.9 + sway) * Matrix.CreateTranslation(width - 162 + (i * 15), y + 44 + (i % 2 * 5))))
            {
                context.DrawEllipse(Solid(i % 2 == 0 ? "#3E6B34" : "#56863F", 0.95), null, new Point(9, 0), 10, 4.5);
            }
        }

        var breath = Math.Sin(_time * 1.1) * 0.7;
        context.DrawEllipse(Solid("#5B4630", 1), null, new Point(x, y + 17), 21 + breath, 28);
        context.DrawEllipse(Solid("#A58A63", 1), null, new Point(x, y + 23), 13 + breath, 19);

        for (var i = 0; i < 6; i++)
        {
            context.DrawEllipse(Solid("#5B4630", 0.8), null, new Point(x - 6 + (i % 3 * 6), y + 15 + (i / 3 * 9)), 2, 2.6);
        }

        // Голова поворачивается редко и плавно.
        var turn = Math.Clamp(Math.Sin(_time * 0.33) * 3, -1, 1) * 6;
        context.DrawGeometry(Solid("#5B4630", 1), null, Polygon(new(x - 20, y - 26), new(x - 4, y - 18), new(x - 17, y - 4)));
        context.DrawGeometry(Solid("#5B4630", 1), null, Polygon(new(x + 20, y - 26), new(x + 4, y - 18), new(x + 17, y - 4)));
        context.DrawEllipse(Solid("#6B5439", 1), null, new Point(x, y - 6), 21, 17);

        var open = _time % 4.6 < 0.18 ? 0.1 : 1.0;

        foreach (var side in new[] { -1, 1 })
        {
            var eye = new Point(x + (side * 9) + turn, y - 7);
            context.DrawEllipse(Solid("#C9AE82", 1), null, eye, 9, 9);
            context.DrawEllipse(Solid("#FFD84A", 1), null, eye, 6.4, 6.4 * open);
            context.DrawEllipse(Solid("#120C06", 1), null, eye, 3.3, 3.3 * open);
        }

        context.DrawGeometry(Solid("#E0A030", 1), null, Polygon(new(x + turn - 3, y - 2), new(x + turn + 3, y - 2), new(x + turn, y + 6)));
    }

    // Крепость на льдине с развевающимися флагами; под вкладками тают сосульки.
    private void DrawIceCastle(DrawingContext context, double width, double height)
    {
        var x = width - 208;
        var floor = height;
        (double X, double Width, double Height)[] towers = [(0, 40, 150), (132, 40, 162), (62, 46, 214), (30, 112, 92)];

        for (var index = 0; index < towers.Length; index++)
        {
            var tower = towers[index];
            var left = x + tower.X;
            var top = floor - tower.Height;
            context.FillRectangle(Solid("#A9D3EA", 1), new Rect(left, top, tower.Width, tower.Height));
            context.FillRectangle(Solid("#7FB9DA", 1), new Rect(left + (tower.Width * 0.62), top, tower.Width * 0.38, tower.Height));

            if (index == 3)
            {
                for (var i = 0; i < 6; i++)
                {
                    context.FillRectangle(Solid("#A9D3EA", 1), new Rect(left + (i * 20), top - 9, 12, 9));
                }

                context.DrawRectangle(Solid("#2F6E96", 1), null, new Rect(left + 42, floor - 50, 28, 70), 14, 14);
                continue;
            }

            var middle = left + (tower.Width / 2);
            context.DrawGeometry(Solid("#4F98C4", 1), null, Polygon(new(left - 6, top), new(middle, top - 50), new(left + tower.Width + 6, top)));
            context.DrawGeometry(Solid("#8CC4E2", 1), null, Polygon(new(left - 6, top), new(middle, top - 50), new(middle, top)));

            var light = 0.75 + (0.25 * Math.Sin((_time * 1.6) + (index * 2)));
            context.DrawRectangle(Solid("#FFD98A", light), null, new Rect(middle - 5, top + 20, 10, 18), 5, 5);
            DrawFlag(context, middle, top - 50, index);
        }

        for (var (iceX, i) = (12.0, 0); iceX < width; iceX += 34, i++)
        {
            var p = _particles[i % _particles.Length];
            var length = 4 + (p.Size * 9);
            context.DrawGeometry(Solid("#6FB1D6", 0.6), null, Polygon(new(iceX - 6, CeilingY - 2), new(iceX + 6, CeilingY - 2), new(iceX, CeilingY + length)));
            context.DrawGeometry(Solid("#FFFFFF", 0.65), null, Polygon(new(iceX - 6, CeilingY - 2), new(iceX - 1, CeilingY - 2), new(iceX, CeilingY + length)));

            var cycle = DripCycle(p);

            if (p.X > 0.6 && cycle > 0.8)
            {
                var fall = (cycle - 0.8) / 0.2;
                context.DrawEllipse(Solid("#2E86B8", 0.7 * (1 - fall)), null, new Point(iceX, CeilingY + length + (fall * fall * 260)), 1.7, 2.8);
            }
        }
    }

    private void DrawFlag(DrawingContext context, double x, double y, int index)
    {
        context.DrawLine(Line("#2F6E96", 1, 1.8), new Point(x, y + 2), new Point(x, y - 24));
        var upper = new Point[7];
        var lower = new Point[7];

        for (var i = 0; i < 7; i++)
        {
            var wave = Math.Sin((_time * 4) - (i * 0.9) + index) * i * 0.55;
            upper[i] = new Point(x + (i * 4.2), y - 24 + wave);
            lower[6 - i] = new Point(x + (i * 4.2), y - 12 + wave - (i * 0.4));
        }

        context.DrawGeometry(Solid("#0E74A8", 1), null, Polygon([.. upper, .. lower]));
    }

    // Паук спускается на паутинке, из темноты кто-то смотрит, на цепи качается клетка.
    private void DrawDungeonDwellers(DrawingContext context, double width, double height)
    {
        var x = width - 148;
        var y = CeilingY + 60 + ((0.5 - (0.5 * Math.Cos(_time * 0.22))) * height * 0.42);
        var sway = Math.Sin(_time * 0.8) * 5;
        context.DrawLine(Line("#C8D2DA", 0.4, 1), new Point(x, 0), new Point(x + sway, y));

        for (var side = -1; side <= 1; side += 2)
        {
            for (var leg = 0; leg < 4; leg++)
            {
                var step = Math.Sin((_time * 4) + (leg * 1.6) + side) * 2.4;
                var knee = new Point(x + sway + (side * (13 + leg)), y - 7 + (leg * 5) + step);
                var foot = new Point(x + sway + (side * (20 - leg)), y + 3 + (leg * 7) + step);
                context.DrawGeometry(null, Line("#0A0A0C", 1, 2), Lines([[new Point(x + sway, y + 4), knee, foot]]));
            }
        }

        context.DrawEllipse(Solid("#0A0A0C", 1), null, new Point(x + sway, y - 2), 9.5, 12);
        context.DrawEllipse(Solid("#17181B", 1), null, new Point(x + sway, y + 12), 6, 5.6);
        context.DrawGeometry(Solid("#C8402F", 0.95), null, Polygon(new(x + sway - 3.4, y - 7), new(x + sway + 3.4, y - 7), new(x + sway, y - 1), new(x + sway + 3.4, y + 5), new(x + sway - 3.4, y + 5), new(x + sway, y - 1)));
        Dot(context, x + sway - 2.4, y + 14, 1.4, "#FF5A4A", 1);
        Dot(context, x + sway + 2.4, y + 14, 1.4, "#FF5A4A", 1);

        // Глаза открываются по очереди и моргают.
        for (var i = 0; i < 3; i++)
        {
            var p = _particles[50 + i];
            var show = Math.Clamp(Math.Sin((_time * 0.28) + (i * 2.1)) * 4, 0, 1);
            var open = (_time + (i * 1.3)) % 3.7 < 0.16 ? 0.1 : 1.0;
            var eyeX = 58 + (i * 56);
            var eyeY = height - 34 - (p.Y * 72);

            foreach (var offset in new[] { -7, 7 })
            {
                context.DrawEllipse(Solid("#F2C62E", 0.9 * show), null, new Point(eyeX + offset, eyeY), 4.4, 3.2 * open);
                context.DrawEllipse(Solid("#0A0A0C", show), null, new Point(eyeX + offset, eyeY), 1.2, 3 * open);
            }
        }

        DrawCage(context, width - 70, height);
    }

    private void DrawCage(DrawingContext context, double x, double height)
    {
        var top = height * 0.60;

        using (context.PushTransform(Matrix.CreateRotation(Math.Sin(_time * 0.7) * 0.05) * Matrix.CreateTranslation(x, top - 130)))
        {
            // Цепь тянется до самой кромки под вкладками.
            for (var link = -(int)Math.Max(0, (top - 130 - CeilingY) / 14); link < 9; link++)
            {
                context.DrawEllipse(null, Line("#5B636B", 1, 2.2), new Point(0, 6 + (link * 14)), (link & 1) == 0 ? 3.6 : 1.4, 8);
            }

            context.DrawGeometry(null, Line("#5B636B", 1, 3), Lines([[new(-30, 158), new(-20, 138), new(0, 130), new(20, 138), new(30, 158)]]));

            for (var bar = -30; bar <= 30; bar += 12)
            {
                context.DrawLine(Line("#5B636B", 1, 2.6), new Point(bar, 158), new Point(bar, 238));
            }

            // Череп узника.
            context.DrawEllipse(Solid("#D8D2BE", 1), null, new Point(4, 220), 12, 11);
            context.DrawRectangle(Solid("#D8D2BE", 1), null, new Rect(-3, 226, 14, 10), 2, 2);
            Dot(context, 0, 220, 3, "#141517", 1);
            Dot(context, 9, 220, 3, "#141517", 1);

            context.FillRectangle(Solid("#6C757E", 1), new Rect(-34, 156, 68, 5));
            context.FillRectangle(Solid("#6C757E", 1), new Rect(-34, 236, 68, 6));
        }
    }

    // Перо выводит на карте путь, ставит крест у цели, и чернила понемногу бледнеют.
    private void DrawQuill(DrawingContext context, double width, double height)
    {
        const double period = 26;
        var moment = _time % period;
        var progress = Math.Clamp(moment / 15, 0, 1);
        var fade = Math.Clamp((period - moment) / 5, 0, 1);
        var count = Math.Max(2, (int)(progress * 80) + 1);

        Point At(double t) => new(
            (width * 0.03) + 400 + (t * Math.Max(0, width - 660)),
            height - 46 - (Math.Sin(t * Math.PI * 2.2) * 26));

        var path = new Point[count];

        for (var i = 0; i < count; i++)
        {
            path[i] = At(i / 80.0);
        }

        context.DrawGeometry(null, new ImmutablePen(Solid("#8C2F1E", 0.8 * fade), 2.6, new ImmutableDashStyle([3, 2.4], 0)), Lines([path]));

        if (progress >= 1)
        {
            var goal = At(1);
            context.DrawLine(Line("#8C2F1E", 0.9 * fade, 3.4), goal + new Vector(-8, -8), goal + new Vector(8, 8));
            context.DrawLine(Line("#8C2F1E", 0.9 * fade, 3.4), goal + new Vector(8, -8), goal + new Vector(-8, 8));
        }

        var tip = path[^1];
        var writing = progress < 1 ? Math.Sin(_time * 9) * 0.05 : 0;

        // Закончив путь, перо приподнимается и ждёт.
        var lift = progress < 1 ? 0 : 14 + (Math.Sin(_time * 1.2) * 3);

        using (context.PushTransform(Matrix.CreateRotation(0.5 + writing) * Matrix.CreateTranslation(tip.X, tip.Y - lift)))
        {
            context.DrawGeometry(Solid("#FBF5E6", 1), Line("#8A6B3A", 0.9, 1.1), QuillShape.Value);
            context.DrawLine(Line("#8A6B3A", 0.9, 1.5), new Point(0, 0), new Point(2, -92));

            for (var i = 0; i < 5; i++)
            {
                context.DrawLine(Line("#8A6B3A", 0.45, 1), new Point(1, -34 - (i * 11)), new Point(10, -42 - (i * 11)));
                context.DrawLine(Line("#8A6B3A", 0.45, 1), new Point(1, -34 - (i * 11)), new Point(-7, -42 - (i * 11)));
            }
        }
    }

    // Котёл кипит: пузыри лопаются, пар уходит вверх, зелье стекает по боку.
    private void DrawCauldron(DrawingContext context, double height)
    {
        const double x = 104;
        var y = height - 66;

        Glow(context, x, y - 40, 150, "#5FE08A", 0.26 * Flicker(0.7, 0.15));

        // Огонь под котлом.
        for (var i = 0; i < 5; i++)
        {
            var light = Flicker(i * 1.7, 0.3);
            context.DrawGeometry(Solid("#3DBD69", 0.85), null, Flame(x - 34 + (i * 17), height - 2, 8, 27 * light, Math.Sin((_time * 3) + i) * 4));
        }

        context.DrawEllipse(Solid("#1B1626", 1), Line("#4B3D6B", 1, 2), new Point(x, y), 62, 48);
        context.DrawEllipse(Solid("#2A2239", 1), Line("#5A4A80", 1, 2.4), new Point(x, y - 34), 58, 13);
        context.DrawEllipse(Solid("#4FD07C", 1), null, new Point(x, y - 34), 50, 9);
        context.DrawEllipse(Solid("#5A4A80", 0.45), null, new Point(x - 34, y - 2), 7, 20);

        for (var i = 0; i < 9; i++)
        {
            var p = _particles[i];
            var life = Fraction((_time * (0.35 + (p.Speed * 0.35))) + p.Phase);
            var size = (3 + (p.Size * 6)) * life;
            context.DrawEllipse(
                Solid("#8CF5B0", life > 0.92 ? 0.2 : 0.9), Line("#D6FFE4", 0.6, 1), new Point(x - 40 + (p.X * 80), y - 36 - (life * 6)), size, size);
        }

        for (var i = 0; i < 8; i++)
        {
            var p = _particles[12 + i];
            var life = Fraction((_time * (0.08 + (p.Speed * 0.05))) + p.Phase);
            var steamX = x - 26 + (p.X * 52) + (Math.Sin((_time * 0.8) + (p.Phase * 14)) * 20 * life);
            Glow(context, steamX, y - 50 - (life * 170), 20 + (life * 44), "#5FE08A", 0.24 * Math.Sin(life * Math.PI));
        }

        var drip = Fraction(_time * 0.09);
        var length = Math.Min(1, drip * 1.6) * 42;
        context.DrawRectangle(Solid("#4FD07C", drip > 0.8 ? (1 - drip) * 5 : 1), null, new Rect(x + 28, y - 28, 7, length), 3.5, 3.5);
    }

    // Небесная сфера: планеты идут по наклонным орбитам вокруг звезды.
    private void DrawOrrery(DrawingContext context, double width, double height)
    {
        var center = new Point(width - 180, height * 0.66);
        var pulse = 1 + (Math.Sin(_time * 1.2) * 0.06);
        (double Radius, double Speed, double Size, string Color)[] planets =
            [(52, 0.62, 5, "#7FD6FF"), (86, 0.37, 8, "#FF9AC2"), (122, 0.24, 6.5, "#8CF5C8"), (158, 0.15, 11, "#FFC97A")];

        using (context.PushTransform(Matrix.CreateRotation(-0.35) * Matrix.CreateTranslation(center.X, center.Y)))
        {
            foreach (var planet in planets)
            {
                context.DrawEllipse(null, Line("#B79CFF", 0.36, 1.3), new Point(0, 0), planet.Radius, planet.Radius * 0.42);
            }

            // Планеты за звездой рисуются раньше неё, перед звездой — позже.
            foreach (var front in new[] { false, true })
            {
                for (var index = 0; index < planets.Length; index++)
                {
                    var planet = planets[index];
                    var angle = (_time * planet.Speed) + (index * 1.9);

                    if (Math.Sin(angle) >= 0 != front)
                    {
                        continue;
                    }

                    var place = new Point(Math.Cos(angle) * planet.Radius, Math.Sin(angle) * planet.Radius * 0.42);
                    var size = planet.Size * (1 + (Math.Sin(angle) * 0.18));
                    Glow(context, place.X, place.Y, size * 2.6, planet.Color, 0.35);
                    context.DrawEllipse(Solid(planet.Color, 1), null, place, size, size);
                    context.DrawEllipse(Solid("#FFFFFF", 0.45), null, place + new Vector(-size * 0.3, -size * 0.3), size * 0.3, size * 0.3);

                    if (index == 3)
                    {
                        context.DrawEllipse(null, Line("#FFE6B8", 0.8, 1.8), place, size * 1.8, size * 0.5);
                    }
                }

                if (!front)
                {
                    Glow(context, 0, 0, 56 * pulse, "#FFE6A0", 0.6);
                    context.DrawEllipse(Solid("#FFF3CE", 1), null, new Point(0, 0), 14 * pulse, 14 * pulse);
                }
            }
        }
    }

    private static readonly Lazy<Geometry> QuillShape = new(CreateQuill);

    private static StreamGeometry CreateQuill()
    {
        var geometry = new StreamGeometry();
        using var draw = geometry.Open();
        draw.BeginFigure(new Point(0, -22), true);
        draw.CubicBezierTo(new Point(17, -40), new Point(17, -78), new Point(3, -104));
        draw.CubicBezierTo(new Point(-12, -80), new Point(-13, -44), new Point(0, -22));
        draw.EndFigure(true);
        return geometry;
    }
}
