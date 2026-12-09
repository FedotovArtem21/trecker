using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Interop;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using Tracker.Shared;

namespace Tracker.Windows;

public partial class MainWindow : Window
{
    readonly CultureInfo ru = CultureInfo.GetCultureInfo("ru-RU");
    readonly TrackerClient client = new();
    DateOnly selected = DateOnly.FromDateTime(DateTime.Today);
    string period = "day", page = "Главная";
    readonly SolidColorBrush white = Brush("#F4F4F4"), muted = Brush("#9B9B9B"), green = Brush("#37D297"), line = Brush("#323232");
    readonly Brush[] accents = [Brush("#8D83ED"), Brush("#37D297"), Brush("#F2A813"), Brush("#58A8EA")];
    bool loading, navigating;

    public MainWindow() { InitializeComponent(); SourceInitialized += (_, _) => SetDarkTitleBar(); Loaded += async (_, _) => await Render(); }
    [DllImport("dwmapi.dll")]
    static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);
    void SetDarkTitleBar()
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        var enabled = 1;
        DwmSetWindowAttribute(hwnd, 20, ref enabled, sizeof(int));
        // DWM uses COLORREF (BGR): #1B1B1B caption and near-white text.
        var caption = 0x001B1B1B;
        var captionText = 0x00F4F4F4;
        DwmSetWindowAttribute(hwnd, 35, ref caption, sizeof(int));
        DwmSetWindowAttribute(hwnd, 36, ref captionText, sizeof(int));
    }
    static SolidColorBrush Brush(string hex) => new((Color)ColorConverter.ConvertFromString(hex));
    static void Add(Panel p, params UIElement[] elements) { foreach (var e in elements) p.Children.Add(e); }
    TextBlock Text(string text, int size = 14, Brush? color = null, FontWeight? weight = null) => new() { Text = text, FontSize = size, Foreground = color ?? white, FontWeight = weight ?? FontWeights.Normal, FontFamily = new FontFamily(size >= 17 && !text.Any(c => c >= '\u0400' && c <= '\u04FF') ? "Bahnschrift" : "Segoe UI"), TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
    Brush Accent(string? hex) { try { return Brush(hex ?? "#37D297"); } catch { return green; } }
    Border Card(UIElement content, Thickness? margin = null, Brush? background = null) => new() { Child = content, Background = background ?? Brush("#191919"), CornerRadius = new CornerRadius(14), BorderBrush = Brush("#292929"), BorderThickness = new Thickness(1), Padding = new Thickness(20), Margin = margin ?? new Thickness(0,0,0,16) };
    Button Button(string label, Action click, bool filled = false)
    {
        var b = new Button { Content = label, Foreground = filled ? Brush("#101010") : white, Background = filled ? green : Brush("#242424"), BorderBrush = filled ? green : Brush("#3A3A3A"), BorderThickness = new Thickness(1), Padding = new Thickness(15,9,15,9), Margin = new Thickness(0,0,8,0), Cursor = System.Windows.Input.Cursors.Hand, FontSize = 14,HorizontalAlignment=HorizontalAlignment.Left };
        var template=new ControlTemplate(typeof(System.Windows.Controls.Button)); var border=new FrameworkElementFactory(typeof(Border));border.Name="Chrome";border.SetValue(Border.BackgroundProperty,new TemplateBindingExtension(System.Windows.Controls.Button.BackgroundProperty));border.SetValue(Border.BorderBrushProperty,new TemplateBindingExtension(System.Windows.Controls.Button.BorderBrushProperty));border.SetValue(Border.BorderThicknessProperty,new TemplateBindingExtension(System.Windows.Controls.Button.BorderThicknessProperty));border.SetValue(Border.CornerRadiusProperty,new CornerRadius(11));
        var presenter=new FrameworkElementFactory(typeof(ContentPresenter));presenter.SetValue(ContentPresenter.HorizontalAlignmentProperty,HorizontalAlignment.Center);presenter.SetValue(ContentPresenter.VerticalAlignmentProperty,VerticalAlignment.Center);presenter.SetValue(ContentPresenter.MarginProperty,new TemplateBindingExtension(System.Windows.Controls.Button.PaddingProperty));border.AppendChild(presenter);template.VisualTree=border;
        var hover=new Trigger { Property=IsMouseOverProperty,Value=true };hover.Setters.Add(new Setter(Border.BackgroundProperty,Brush(filled?"#78F0B7":"#363636"),"Chrome"));hover.Setters.Add(new Setter(Border.BorderBrushProperty,Brush(filled?"#A9FFD3":"#696969"),"Chrome"));template.Triggers.Add(hover);
        var pressed=new Trigger { Property=ButtonBase.IsPressedProperty,Value=true };pressed.Setters.Add(new Setter(Border.BackgroundProperty,Brush(filled?"#29B77E":"#484848"),"Chrome"));template.Triggers.Add(pressed);
        b.Template=template;b.Click += (_,_) => click(); return b;
    }
    TextBox Input(string value = "", int width = 250) => new() { Text = value, Width = width,HorizontalAlignment=HorizontalAlignment.Left, Background = Brush("#151515"), Foreground = white, CaretBrush = white, BorderBrush = line, BorderThickness = new Thickness(1), Padding = new Thickness(14,11,14,11), FontSize = 15, Margin = new Thickness(0,6,12,12) };
    ProgressBar Bar(decimal value, Brush color) => new() { Value = Math.Clamp((double)value,0,100), Maximum = 100, Height = 5, Foreground = color, Background = line, BorderThickness = new Thickness(0), Margin = new Thickness(0,12,0,8) };
    async Task Run(Func<Task> work) { try { await work(); } catch(Exception ex) { MessageBox.Show(this,ex.Message,"Не удалось выполнить действие",MessageBoxButton.OK,MessageBoxImage.Warning); } }
    async Task Render()
    {
        if(loading) return; loading=true;
        try { Body.Children.Clear(); await DrawHeader(); if(page=="Главная") await DrawHome(); else if(page=="Календарь") await DrawCalendar(); else await DrawStatistics(); }
        catch(Exception ex) { Add(Body,Text("Ошибка: "+ex.Message,15,Brush("#EF8D8D"))); }
        finally { loading=false; }
    }
    Task DrawHeader()
    {
        var top = new Grid { Margin = new Thickness(0,0,0,20) };
        top.ColumnDefinitions.Add(new ColumnDefinition { Width=new GridLength(1,GridUnitType.Star) });
        top.ColumnDefinitions.Add(new ColumnDefinition { Width=GridLength.Auto });
        top.ColumnDefinitions.Add(new ColumnDefinition { Width=new GridLength(1,GridUnitType.Star) });
        var title=Text(selected.ToDateTime(TimeOnly.MinValue).ToString("d MMMM yyyy",ru),25,white,FontWeights.SemiBold);
        Grid.SetColumn(title,0); top.Children.Add(title);
        var logo=new Image { Source=new BitmapImage(new Uri("pack://application:,,,/Assets/ritm-logo.png")), Width=44, Height=44, Stretch=Stretch.Uniform, ToolTip="Ритм" };
        Grid.SetColumn(logo,1); top.Children.Add(logo);
        var add=Button("+ Добавить привычку",()=>_ = Run(DrawCreate),true);
        add.HorizontalAlignment=HorizontalAlignment.Right; add.Margin=new Thickness(0);
        Grid.SetColumn(add,2); top.Children.Add(add); Body.Children.Add(top);
        var nav=new WrapPanel { Margin=new Thickness(0,0,0,24) };
        foreach(var label in new[]{"Главная","Календарь","Статистика"}) { var tab=label; var b=Button(label,()=>{page=tab; _=Render();}); b.Background=page==label?Brush("#353535"):Brush("#141414"); Add(nav,b); }
        Body.Children.Add(nav);
        return Task.CompletedTask;
    }
    async Task DrawHome()
    {
        var periods=new WrapPanel { Margin=new Thickness(0,0,0,20) };
        foreach(var (label,key) in new[]{("День","day"),("Неделя","week"),("Месяц","month"),("Год","year"),("Всё","all")})
        { var choice=key; var b=Button(label,()=>{period=choice;_=Render();}); b.Background=period==key?Brush("#353535"):Brush("#141414"); b.Foreground=period==key?white:muted; Add(periods,b); }
        Body.Children.Add(periods);
        var dates=new WrapPanel { Margin=new Thickness(0,0,0,18) };
        Add(dates,Button("←",()=>Shift(-1)), new TextBlock { Text=PeriodLabel(), FontSize=14, Foreground=muted, VerticalAlignment=VerticalAlignment.Center, Margin=new Thickness(4,0,14,0) }, Button("→",()=>Shift(1)),Button("Сегодня",()=>{selected=DateOnly.FromDateTime(DateTime.Today);_=Render();}));
        Body.Children.Add(dates);
        var stats=await client.Stats(period,selected);
        var complete=stats.Rows.Count(x=>x.Target>0 && x.Actual>=x.Target);
        var overall=stats.Rows.Count==0?0:Math.Round(stats.Rows.Average(x=>Math.Min(100,x.Progress)),0);
        var summary=new StackPanel(); summary.Children.Add(Text("ОБЩИЙ ПРОГРЕСС",12,muted));
        var overview=new DockPanel { Margin=new Thickness(0,14,0,10) };
        var ring=Ring(overall); DockPanel.SetDock(ring,Dock.Left); overview.Children.Add(ring);
        var metrics=new StackPanel { Margin=new Thickness(24,0,0,0),VerticalAlignment=VerticalAlignment.Center };
        Add(metrics,Text("Всего привычек",13,muted),Text(stats.Rows.Count.ToString(),28,white,FontWeights.SemiBold),Text("Выполнено полностью",13,muted),Text($"{complete} из {stats.Rows.Count}",26,green,FontWeights.SemiBold)); overview.Children.Add(metrics);
        summary.Children.Add(overview); summary.Children.Add(Bar(overall,green));
        if(period!="day") { var tiles=new UniformGrid { Columns=3, Margin=new Thickness(0,12,0,0) };Add(tiles,Tile("Всего целей",stats.Rows.Count.ToString(),true),Tile("Выполнено",complete.ToString(),true),Tile("Осталось",(stats.Rows.Count-complete).ToString(),false));summary.Children.Add(tiles); }
        Body.Children.Add(Card(summary,new Thickness(0,0,0,20),Brush("#141414")));
        Add(Body,Text("Мои привычки",20,white,FontWeights.SemiBold));
        if(stats.Rows.Count==0) Body.Children.Add(Card(Text("На этот период целей нет. Нажми «Добавить привычку». История остаётся сохранённой.",15,muted),new Thickness(0,16,0,16)));
        foreach(var row in stats.Rows)
        {
            var color=Accent(row.Color); var stack=new StackPanel();
            var header=new DockPanel(); var value=Text(row.Progress.ToString("0.#",ru)+"%",16,white,FontWeights.SemiBold); DockPanel.SetDock(value,Dock.Right); header.Children.Add(value);
            var nameLine=new StackPanel { Orientation=Orientation.Horizontal }; Add(nameLine,HabitGlyph(row.Unit,color),Text(row.Name,17,white,FontWeights.SemiBold));header.Children.Add(nameLine);
            Add(stack,header,Text($"{row.Actual:N0} / {row.Target:N0} {Unit(row.Unit)}",14,muted),Bar(row.Progress,color));
            if(period=="day")
            {
                var controls=new DockPanel { Margin=new Thickness(0,3,0,0) }; var step=row.Unit=="minutes"?15:row.Unit is "RUB" or "USD"?100:1;
                var plus=Button($"+ {step}",()=>_ = Run(async()=>{await Adjust(row.Id,step); await Render();})); DockPanel.SetDock(plus,Dock.Right); controls.Children.Add(plus);
                Add(controls,Button($"− {step}",()=>_ = Run(async()=>{await Adjust(row.Id,-step); await Render();})));
                stack.Children.Add(controls);
            }
            var detail=Button("История · изменить · удалить",()=>_ = Run(()=>DrawGoalDetail(row.Id))); detail.Margin=new Thickness(0,12,0,0); stack.Children.Add(detail);
            Body.Children.Add(Card(stack,new Thickness(0,14,0,0)));
        }
        if(period=="day")
        {
            var copy=new WrapPanel { Margin=new Thickness(0,22,0,0) };
            Add(copy,Button("Копировать все цели на завтра",()=>_ = Run(async()=>{await client.CopyDay(selected,selected.AddDays(1)); await Render();})),Button("Копировать на дату…",()=>_ = Run(DrawCopy)));
            Body.Children.Add(copy);
        }
        else await DrawTotals(stats);
    }
    async Task Adjust(long id,decimal delta)
    {
        var previous=(await client.History(id)).FirstOrDefault(e=>e.Date==selected)?.Amount ?? 0;
        await client.Entry(new(id,selected,Math.Max(0,previous+delta)));
    }
    async Task DrawGoalDetail(long id)
    {
        var goal=(await client.Goals()).First(g=>g.Id==id);
        Body.Children.Clear(); Add(Body,Button("← К списку",()=>_=Render()),Text(goal.Name,27,white,FontWeights.SemiBold));
        var content=new StackPanel { Margin=new Thickness(0,20,0,0) };
        Add(content,Text($"План: {goal.Target:N0} {Unit(goal.Unit)} · {goal.Repeat}",15,muted),Text("Записать результат за дату",17,white,FontWeights.SemiBold));
        var pickedDate=selected; content.Children.Add(DateField(pickedDate,day=>pickedDate=day));
        var existing=(await client.History(id)).FirstOrDefault(e=>e.Date==selected)?.Amount ?? 0;
        var amount=Input(existing.ToString(ru),180); content.Children.Add(amount);
        content.Children.Add(Button("Сохранить результат",()=>_=Run(async()=>
        {
            if(!decimal.TryParse(amount.Text,NumberStyles.Number,ru,out var value) || value<0) throw new Exception("Введи неотрицательное число");
            selected=pickedDate;
            await client.Entry(new(id,selected,value)); await DrawGoalDetail(id);
        }),true));
        Add(content,Text("История записей",19,white,FontWeights.SemiBold));
        foreach(var entry in await client.History(id)) content.Children.Add(Card(Text($"{entry.Date:dd.MM.yyyy}     {entry.Amount:N0} {Unit(goal.Unit)}",15),new Thickness(0,8,0,0),Brush("#202020")));
        if((await client.History(id)).Count==0) Add(content,Text("Пока нет записей",14,muted));
        var actions=new WrapPanel { Margin=new Thickness(0,25,0,0) };
        Add(actions,Button("Копировать на выбранную дату",()=>_=Run(async()=>{await client.Copy(id,pickedDate); await Render();})),Button("Удалить привычку",()=>_=Run(async()=>
        {
            if(MessageBox.Show(this,$"Удалить «{goal.Name}» вместе с историей?","Подтверждение",MessageBoxButton.YesNo,MessageBoxImage.Question)!=MessageBoxResult.Yes) return;
            await client.Delete(id); await Render();
        })));
        content.Children.Add(actions); Body.Children.Add(Card(content,new Thickness(0,20,0,0)));
    }
    UIElement Tile(string label,string value,bool gapAfter) { var p=new StackPanel(); Add(p,Text(label,13,muted),Text(value,27,white,FontWeights.SemiBold)); return Card(p,new Thickness(0,0,gapAfter?12:0,0),Brush("#202020")); }
    UIElement Ring(decimal progress)
    {
        var canvas=new Canvas { Width=125,Height=125 };
        canvas.Children.Add(new Ellipse { Width=112,Height=112,Stroke=Brush("#303030"),StrokeThickness=10,Margin=new Thickness(6) });
        var angle=Math.Clamp((double)progress,0,99.99)*Math.PI*2/100;
        if(angle>0) { var center=new Point(62,62); var start=new Point(62,11); var end=new Point(62+51*Math.Sin(angle),62-51*Math.Cos(angle)); var fig=new PathFigure { StartPoint=start,IsClosed=false }; fig.Segments.Add(new ArcSegment(end,new Size(51,51),0,angle>Math.PI,SweepDirection.Clockwise,true)); var geo=new PathGeometry(); geo.Figures.Add(fig); canvas.Children.Add(new System.Windows.Shapes.Path { Data=geo,Stroke=green,StrokeThickness=10,StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round }); }
        if(progress>=100) canvas.Children.Add(new Ellipse { Width=112,Height=112,Stroke=green,StrokeThickness=10,Margin=new Thickness(6) });
        var label=Text($"{progress:0}%",27,white,FontWeights.Bold); label.Width=125; label.Height=40; label.TextAlignment=TextAlignment.Center; Canvas.SetTop(label,42);canvas.Children.Add(label); return canvas;
    }
    string PeriodLabel() { var start=period switch { "week"=>selected.AddDays(-((int)selected.DayOfWeek+6)%7),"month"=>new DateOnly(selected.Year,selected.Month,1),"year"=>new DateOnly(selected.Year,1,1),_=>selected }; return period switch { "week"=>$"{start:dd.MM.yyyy} — {start.AddDays(6):dd.MM.yyyy}","month"=>start.ToDateTime(TimeOnly.MinValue).ToString("MMMM yyyy",ru),"year"=>selected.Year.ToString(),"all"=>"Всё время",_=>selected.ToString("dd.MM.yyyy") }; }
    void Shift(int direction) => _=Slide(direction,()=>selected=period switch { "week"=>selected.AddDays(7*direction),"month"=>selected.AddMonths(direction),"year"=>selected.AddYears(direction),"all"=>selected,_=>selected.AddDays(direction) });
    FrameworkElement DateField(DateOnly initial,Action<DateOnly> changed)
    {
        var current=initial;
        var field=new StackPanel { Margin=new Thickness(0,8,0,16), HorizontalAlignment=HorizontalAlignment.Left };
        var dateButton=Button(current.ToString("dd.MM.yyyy"),()=>{});
        dateButton.Width=220; dateButton.Margin=new Thickness(0);
        var popup=new Popup { PlacementTarget=dateButton, Placement=PlacementMode.Bottom, StaysOpen=false, AllowsTransparency=true };
        var body=new StackPanel();
        popup.Child=new Border { Background=Brush("#1D1D1D"), BorderBrush=Brush("#383838"), BorderThickness=new Thickness(1), CornerRadius=new CornerRadius(12), Padding=new Thickness(12), Child=body };
        var shown=new DateOnly(current.Year,current.Month,1);
        void DrawMonth()
        {
            body.Children.Clear();
            var header=new DockPanel { Margin=new Thickness(0,0,0,10) };
            var previous=Button("‹",()=>{shown=shown.AddMonths(-1);DrawMonth();});
            var next=Button("›",()=>{shown=shown.AddMonths(1);DrawMonth();});
            DockPanel.SetDock(previous,Dock.Left); DockPanel.SetDock(next,Dock.Right);
            header.Children.Add(previous); header.Children.Add(next);
            header.Children.Add(Text(shown.ToDateTime(TimeOnly.MinValue).ToString("MMMM yyyy",ru),15,white,FontWeights.SemiBold));
            body.Children.Add(header);
            var grid=new UniformGrid { Columns=7, Width=294 };
            foreach(var dayName in new[]{"Пн","Вт","Ср","Чт","Пт","Сб","Вс"})
                grid.Children.Add(new TextBlock { Text=dayName, Foreground=muted, TextAlignment=TextAlignment.Center, Margin=new Thickness(0,4,0,7) });
            for(var i=0;i<((int)shown.DayOfWeek+6)%7;i++) grid.Children.Add(new Border());
            for(var day=1;day<=DateTime.DaysInMonth(shown.Year,shown.Month);day++)
            {
                var chosen=new DateOnly(shown.Year,shown.Month,day);
                var cell=Button(day.ToString(),()=>{current=chosen;changed(chosen);dateButton.Content=chosen.ToString("dd.MM.yyyy");popup.IsOpen=false;});
                cell.Width=38; cell.Height=36; cell.Padding=new Thickness(0); cell.Margin=new Thickness(2);
                if(chosen==current) { cell.Background=Brush("#18382D");cell.BorderBrush=green; }
                grid.Children.Add(cell);
            }
            body.Children.Add(grid);
        }
        dateButton.Click+=(_,_)=>{DrawMonth();popup.IsOpen=true;};
        field.Children.Add(dateButton);field.Children.Add(popup);
        return field;
    }
    async Task Slide(int direction,Action change)
    {
        if(loading || navigating) return;
        navigating=true;
        async Task Animate(double from,double to,double opacityFrom,double opacityTo)
        {
            var move=new TranslateTransform(from,0); Body.RenderTransform=move; Body.Opacity=opacityFrom;
            var done=new TaskCompletionSource();
            var duration=new Duration(TimeSpan.FromMilliseconds(125));
            var translation=new DoubleAnimation(from,to,duration) { EasingFunction=new QuadraticEase { EasingMode=EasingMode.EaseInOut } };
            var fade=new DoubleAnimation(opacityFrom,opacityTo,duration);
            fade.Completed+=(_,_)=>done.TrySetResult();
            move.BeginAnimation(TranslateTransform.XProperty,translation);
            Body.BeginAnimation(OpacityProperty,fade);
            await done.Task;
            move.BeginAnimation(TranslateTransform.XProperty,null); Body.BeginAnimation(OpacityProperty,null);
            move.X=to; Body.Opacity=opacityTo;
        }
        try
        {
            await Animate(0,direction*28,1,0);
            change(); await Render();
            await Animate(-direction*28,0,0,1);
        }
        finally { Body.Opacity=1; Body.RenderTransform=Transform.Identity; navigating=false; }
    }
    static string Unit(string unit)=>unit switch { "minutes"=>"мин", "count"=>"раз", "RUB"=>"₽", "USD"=>"$", "done"=>"выполнено", _=>unit };
    System.Windows.Shapes.Path HabitGlyph(string unit,Brush color)
    {
        var data=unit switch
        {
            "count" => "M3 9 L3 15 M6 6 L6 18 M6 12 L18 12 M18 6 L18 18 M21 9 L21 15 M3 9 L6 9 M3 15 L6 15 M18 9 L21 9 M18 15 L21 15",
            "minutes" => "M12 2 A10 10 0 1 1 11.99 2 M12 6 L12 12 L16 14",
            "RUB" or "USD" => "M3 5 L21 5 Q22 5 22 6 L22 18 Q22 19 21 19 L3 19 Q2 19 2 18 L2 6 Q2 5 3 5 Z M12 8 A4 4 0 1 1 11.99 8 M5 9 L5 10 M19 14 L19 15",
            _ => "M12 2 L14.9 8.3 L22 9.2 L16.8 14 L18.2 21 L12 17.5 L5.8 21 L7.2 14 L2 9.2 L9.1 8.3 Z"
        };
        return new System.Windows.Shapes.Path { Data=Geometry.Parse(data), Stroke=color, StrokeThickness=2, StrokeLineJoin=PenLineJoin.Round, StrokeStartLineCap=PenLineCap.Round, StrokeEndLineCap=PenLineCap.Round, Fill=Brush("#00000000"), Width=22, Height=22, Stretch=Stretch.Uniform, VerticalAlignment=VerticalAlignment.Center, Margin=new Thickness(0,0,10,0) };
    }
    async Task DrawCreate()
    {
        Body.Children.Clear(); Add(Body,Button("← Назад",()=>_=Render()),Text("Новая привычка",27,white,FontWeights.SemiBold));
        var form=new StackPanel { Margin=new Thickness(0,22,0,0) };
        Add(form,Text("Название",14,muted)); var name=Input("",650); form.Children.Add(name);
        Add(form,Text("Тип измерения",14,muted)); var types=new WrapPanel { Margin=new Thickness(0,8,0,16),ItemWidth=215,ItemHeight=46 };
        var repeatType="minutes"; System.Windows.Shapes.Path? previewGlyph=null; var kind=new Dictionary<string,RadioButton>();
        foreach(var (label,key) in new[]{("Количество повторений","count"),("Время","minutes"),("Деньги — рубли","RUB"),("Деньги — доллары","USD"),("Просто выполнить","done")})
        { var rb=Radio(label,"type",key=="minutes"); rb.Checked+=(_,_)=>{repeatType=key;if(previewGlyph!=null) previewGlyph.Data=HabitGlyph(key,previewGlyph.Stroke).Data;}; types.Children.Add(rb); kind[key]=rb; }
        form.Children.Add(types); Add(form,Text("Целевое значение",14,muted)); var target=Input("60",220); form.Children.Add(target);
        Add(form,Text("Периодичность",14,muted)); var rules=new WrapPanel { Margin=new Thickness(0,8,0,14),ItemWidth=215,ItemHeight=46 }; var repeat="daily";
        foreach(var (label,key) in new[]{("Однократно","once"),("Каждый день","daily"),("Определённые дни недели","weekdays"),("Каждую неделю","weekly"),("Каждый месяц","monthly")}) { var rb=Radio(label,"repeat",key=="daily"); rb.Checked+=(_,_)=>repeat=key; rules.Children.Add(rb); }
        form.Children.Add(rules);
        var weekdays=new WrapPanel(); var checks=new List<CheckBox>();
        foreach(var (nameDay,number) in new[]{("Пн",1),("Вт",2),("Ср",3),("Чт",4),("Пт",5),("Сб",6),("Вс",0)}) { var box=new CheckBox { Content=nameDay, Tag=number, Foreground=white, Style=(Style)FindResource("WeekdayCheck") }; checks.Add(box); weekdays.Children.Add(box); }
        Add(form,Text("Дни недели (если выбрано расписание)",12,muted),weekdays,Text("Дата начала",14,muted));
        var selectedStart=selected; form.Children.Add(DateField(selectedStart,day=>selectedStart=day));
        Add(form,Text("Цвет привычки",14,muted));
        var palette=new WrapPanel { Margin=new Thickness(0,10,0,10) };
        var hex=Input("#8D83ED",140);
        var preview=Text("Предпросмотр: новая цель",17,Accent(hex.Text),FontWeights.SemiBold);
        var swatches=new List<(string Hex,Border Mark)>();
        foreach(var shade in new[]{"#8D83ED","#37D297","#F2A813","#58A8EA","#ED7A8F","#D884E8","#F07C55","#E9D477"})
        {
            var picked=shade;var mark=new Border { Width=34,Height=34,CornerRadius=new CornerRadius(17),Background=Accent(shade),BorderBrush=white,BorderThickness=new Thickness(shade==hex.Text?2:0),Margin=new Thickness(0,0,10,0),ToolTip=shade,Cursor=System.Windows.Input.Cursors.Hand };
            mark.MouseLeftButtonUp+=(_,_)=>{hex.Text=picked;preview.Foreground=Accent(picked);if(previewGlyph!=null) previewGlyph.Stroke=Accent(picked);};swatches.Add((shade,mark));palette.Children.Add(mark);
        }
        form.Children.Add(palette);Add(form,Text("Свой цвет (#RRGGBB)",12,muted));form.Children.Add(hex);
        hex.TextChanged+=(_,_)=>{if(System.Text.RegularExpressions.Regex.IsMatch(hex.Text,"^#[0-9A-Fa-f]{6}$")) preview.Foreground=Accent(hex.Text);if(previewGlyph!=null && System.Text.RegularExpressions.Regex.IsMatch(hex.Text,"^#[0-9A-Fa-f]{6}$")) previewGlyph.Stroke=Accent(hex.Text);foreach(var (shade,mark) in swatches) mark.BorderThickness=new Thickness(string.Equals(shade,hex.Text,StringComparison.OrdinalIgnoreCase)?2:0);};
        previewGlyph=HabitGlyph(repeatType,Accent(hex.Text)); var previewLine=new StackPanel { Orientation=Orientation.Horizontal }; Add(previewLine,previewGlyph,preview); form.Children.Add(previewLine);
        name.TextChanged+=(_,_)=>preview.Text=$"Предпросмотр: {name.Text} · {target.Text} {Unit(repeatType)}";
        var save=Button("Сохранить привычку",()=>_ = Run(async()=>
        {
            if(!decimal.TryParse(target.Text,NumberStyles.Number,ru,out var amount) || amount<=0) throw new Exception("Укажи цель больше нуля");
            if(repeatType=="done") amount=1;
            if(repeatType=="count" && decimal.Truncate(amount)!=amount) throw new Exception("Количество повторений должно быть целым");
            var rule=repeat=="weekdays"?"weekdays:"+string.Join(',',checks.Where(x=>x.IsChecked==true).Select(x=>x.Tag)):repeat;
            if(rule=="weekdays:") throw new Exception("Выбери хотя бы один день недели");
            if(!System.Text.RegularExpressions.Regex.IsMatch(hex.Text,"^#[0-9A-Fa-f]{6}$")) throw new Exception("Цвет должен быть в формате #RRGGBB");
            await client.Add(new(name.Text,amount,repeatType,rule,selectedStart,hex.Text));
            page="Главная"; await Render();
        }),true); save.Margin=new Thickness(0,20,0,0); form.Children.Add(save);
        Body.Children.Add(Card(form,new Thickness(0,20,0,0),Brush("#101010")));
    }
    RadioButton Radio(string label,string group,bool selected)
    {
        var radio=new RadioButton { Content=label,GroupName=group,IsChecked=selected,Foreground=white,FontSize=14,FontFamily=new FontFamily("Segoe UI"),Margin=new Thickness(0,0,9,7),Padding=new Thickness(13,9,13,9),Cursor=System.Windows.Input.Cursors.Hand };
        var template=new ControlTemplate(typeof(RadioButton)); var border=new FrameworkElementFactory(typeof(Border));border.Name="Choice";border.SetValue(Border.BackgroundProperty,Brush("#202020"));border.SetValue(Border.BorderBrushProperty,Brush("#3A3A3A"));border.SetValue(Border.BorderThicknessProperty,new Thickness(1));border.SetValue(Border.CornerRadiusProperty,new CornerRadius(10));
        var text=new FrameworkElementFactory(typeof(ContentPresenter));text.SetValue(ContentPresenter.MarginProperty,new TemplateBindingExtension(RadioButton.PaddingProperty));text.SetValue(ContentPresenter.VerticalAlignmentProperty,VerticalAlignment.Center);border.AppendChild(text);template.VisualTree=border;
        var active=new Trigger { Property=RadioButton.IsCheckedProperty,Value=true };active.Setters.Add(new Setter(Border.BackgroundProperty,Brush("#18382D"),"Choice"));active.Setters.Add(new Setter(Border.BorderBrushProperty,green,"Choice"));template.Triggers.Add(active);
        var hover=new Trigger { Property=IsMouseOverProperty,Value=true };hover.Setters.Add(new Setter(Border.BorderBrushProperty,Brush("#8ACBAB"),"Choice"));template.Triggers.Add(hover);
        radio.Template=template;return radio;
    }
    Task DrawCopy()
    {
        Body.Children.Clear(); Add(Body,Button("← Назад",()=>_=Render()),Text("Копировать цели дня",26,white,FontWeights.SemiBold));
        var form=new StackPanel { Margin=new Thickness(0,25,0,0) }; Add(form,Text("Откуда",14,muted)); var sourceDate=selected; form.Children.Add(DateField(sourceDate,day=>sourceDate=day));
        Add(form,Text("Куда",14,muted)); var destDate=selected.AddDays(1); form.Children.Add(DateField(destDate,day=>destDate=day));
        form.Children.Add(Button("Копировать без прогресса",()=>_=Run(async()=>{await client.CopyDay(sourceDate,destDate); selected=destDate; await Render();}),true));
        Body.Children.Add(Card(form)); return Task.CompletedTask;
    }
    async Task DrawCalendar()
    {
        Add(Body,Text("Календарь активности",24,white,FontWeights.SemiBold));
        var navigation=new WrapPanel { Margin=new Thickness(0,16,0,16) }; Add(navigation,Button("←",()=>{_=Slide(-1,()=>selected=selected.AddMonths(-1));}),new TextBlock { Text=selected.ToDateTime(TimeOnly.MinValue).ToString("MMMM yyyy",ru), FontSize=17, Foreground=white, VerticalAlignment=VerticalAlignment.Center, Margin=new Thickness(4,0,14,0) },Button("→",()=>{_=Slide(1,()=>selected=selected.AddMonths(1));})); Body.Children.Add(navigation);
        var activity=await client.Activity(selected.Year); var map=activity.ToDictionary(x=>x.Date,x=>x.Progress);
        var grid=new UniformGrid { Columns=7 }; foreach(var dayName in new[]{"Пн","Вт","Ср","Чт","Пт","Сб","Вс"}) grid.Children.Add(new TextBlock { Text=dayName,Foreground=muted,FontSize=13,TextAlignment=TextAlignment.Center,Margin=new Thickness(0,0,0,10) });
        var first=new DateOnly(selected.Year,selected.Month,1); for(var i=0;i<((int)first.DayOfWeek+6)%7;i++) grid.Children.Add(new Border());
        for(var day=first;day.Month==selected.Month;day=day.AddDays(1))
        { var current=day; var pct=map.GetValueOrDefault(day); var b=Button($"{day.Day}\n{pct:0}%",()=>{selected=current;period="day";page="Главная";_=Render();}); b.Background=pct>=100?Brush("#176B45"):pct>0?Brush("#244936"):Brush("#222222"); b.Margin=new Thickness(3); b.Height=58; b.HorizontalAlignment=HorizontalAlignment.Stretch; if(day==selected) b.BorderBrush=green; grid.Children.Add(b); }
        Body.Children.Add(Card(grid));
    }
    async Task DrawStatistics()
    {
        Add(Body,Text("Статистика",25,white,FontWeights.SemiBold));
        var weekly=await client.Stats("week",selected); var aggregate=weekly.Rows.Count==0?0:Math.Round(weekly.Rows.Average(r=>Math.Min(100,r.Progress)),1);
        var summary=new StackPanel(); Add(summary,Text("ОБЩИЙ ПРОГРЕСС ЗА НЕДЕЛЮ",12,muted),Text($"{aggregate:0.#}%",38,white,FontWeights.Bold),Bar(aggregate,green)); Body.Children.Add(Card(summary,new Thickness(0,22,0,16)));
        var monday=selected.AddDays(-((int)selected.DayOfWeek+6)%7);
        foreach(var row in weekly.Rows)
        {
            var stack=new StackPanel(); var heading=new StackPanel { Orientation=Orientation.Horizontal }; Add(heading,HabitGlyph(row.Unit,Accent(row.Color)),Text(row.Name,20,white,FontWeights.SemiBold)); Add(stack,heading,Text($"{row.Progress:0.#}%      {row.Actual:N0} / {row.Target:N0} {Unit(row.Unit)}",16,muted),Bar(row.Progress,Accent(row.Color)));
            var days=new List<(DateOnly Day,decimal Actual,decimal Plan)>();
            for(var i=0;i<7;i++) { var day=monday.AddDays(i);var result=await client.Stats("day",day);var entry=result.Rows.FirstOrDefault(x=>x.Name==row.Name&&x.Unit==row.Unit);days.Add((day,entry?.Actual??0,entry?.Target??0)); }
            var max=Math.Max(1,days.Max(d=>Math.Max(d.Actual,d.Plan)));
            var chart=new UniformGrid { Columns=7,Margin=new Thickness(0,20,0,4) };
            foreach(var d in days)
            {
                var column=new StackPanel { Margin=new Thickness(3,0,3,0),HorizontalAlignment=HorizontalAlignment.Center };
                var bars=new StackPanel { Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Bottom,Height=130 };
                var actual=new Border { Width=15,Height=Math.Max(2,(double)(d.Actual/max)*125),Background=Accent(row.Color),CornerRadius=new CornerRadius(4,4,0,0),ToolTip=$"Выполнено {d.Actual} {Unit(row.Unit)}",VerticalAlignment=VerticalAlignment.Bottom,Margin=new Thickness(2,0,2,0) };
                var plan=new Border { Width=15,Height=Math.Max(2,(double)(d.Plan/max)*125),Background=Brush("#B65786"),CornerRadius=new CornerRadius(4,4,0,0),ToolTip=$"План {d.Plan} {Unit(row.Unit)}",VerticalAlignment=VerticalAlignment.Bottom,Margin=new Thickness(2,0,2,0) };
                Add(bars,actual,plan);Add(column,bars,Text(d.Day.ToDateTime(TimeOnly.MinValue).ToString("ddd",ru),12,muted));chart.Children.Add(column);
            }
            stack.Children.Add(chart); Body.Children.Add(Card(stack));
        }
        Add(Body,Text("Активность за год",22,white,FontWeights.SemiBold));
        var yearNav=new WrapPanel { Margin=new Thickness(0,10,0,12) }; Add(yearNav,Button("←",()=>{_=Slide(-1,()=>selected=selected.AddYears(-1));}),new TextBlock { Text=selected.Year.ToString(), FontSize=16, Foreground=white, VerticalAlignment=VerticalAlignment.Center, Margin=new Thickness(4,0,14,0) },Button("→",()=>{_=Slide(1,()=>selected=selected.AddYears(1));})); Body.Children.Add(yearNav);
        var activity=await client.Activity(selected.Year); var heat=new WrapPanel { MaxWidth=810 };
        foreach(var d in activity) heat.Children.Add(new Border { Width=12,Height=12,Margin=new Thickness(2),ToolTip=$"{d.Date:dd.MM.yyyy}: {d.Progress:0.#}%",Background=d.Progress>=100?Brush("#7DECB0"):d.Progress>=60?Brush("#27B967"):d.Progress>0?Brush("#155A39"):Brush("#292929"),CornerRadius=new CornerRadius(2) });
        Body.Children.Add(Card(heat)); await DrawTotals(await client.Stats("year",selected));
    }
    Task DrawTotals(Stats data)
    {
        var group=data.Rows.GroupBy(r=>r.Unit).Select(g=>new { Unit=g.Key,Actual=g.Sum(x=>x.Actual),Target=g.Sum(x=>x.Target) }).ToList();
        if(group.Count==0) return Task.CompletedTask;
        Add(Body,Text("Статистика за период",19,white,FontWeights.SemiBold)); var tiles=new UniformGrid { Columns=2,Margin=new Thickness(0,16,0,0) };
        foreach(var g in group) { var p=new StackPanel(); Add(p,Text(g.Unit switch { "minutes"=>"Время","count"=>"Повторения","RUB"=>"Заработано ₽","USD"=>"Заработано $",_=>"Выполнено" },14,muted),Text($"{g.Actual:N0} / {g.Target:N0} {Unit(g.Unit)}",24,white,FontWeights.SemiBold),Bar(g.Target>0?g.Actual/g.Target*100:0,green)); tiles.Children.Add(Card(p,new Thickness(0,0,10,10))); } Body.Children.Add(tiles); return Task.CompletedTask;
    }
}
