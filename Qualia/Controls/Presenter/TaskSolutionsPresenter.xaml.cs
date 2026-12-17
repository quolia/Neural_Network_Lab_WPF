using System;
using System.Linq;
using System.Text;
using System.Windows.Media;
using Qualia.Controls.Base;
using Qualia.Tools;
using Qualia.Tools.Functions;

namespace Qualia.Controls.Presenter;

public partial class TaskSolutionsPresenter : BaseUserControl
{
    public TaskSolutionsPresenter()
        : base(0)
    {
        InitializeComponent();

        ShowSolutionsData(new SolutionsData(Array.Empty<Solution>().ToList()));
    }

    public void ShowSolutionsData(SolutionsData data)
    {
        var builder = new StringBuilder();

        var solutions = data.Solutions.OrderBy(s => s.IsExcluded)
            .ThenBy(s => s.Rating)
            .ToList();

        var activeSolutions = solutions.Where(s => !s.IsExcluded)
            .ToList();

        builder.AppendLine(string.Format(Culture.Current,
            "{0, -12} {1} {2, 6} {3, 8}",
            "Function",
            "Execution time, mcsec",
            "Error",
            "Rating"));

        builder.AppendLine(string.Format(Culture.Current,
            "{0, 18} {1, 5} {2, 9} {3, 6}",
            "Min",
            "Last",
            "Average",
            "count"));
        builder.AppendLine();

        foreach (var solution in solutions)
        {
            builder.AppendLine(string.Format(Culture.Current,
                "{0, -10} {1, 7} {2, 5} {3, 9} {4, 6} {5, 8}",
                solution.IsExcluded ? solution.Name + " off" : solution.Name,
                solution.MinTime,
                solution.LastTime,
                solution.AverageTime,
                solution.ErrorsCount,
                solution.Rating));
        }

        builder.AppendLine();
        builder.AppendLine(string.Format(Culture.Current,
            "{0, -10} {1, 7} {2, 5} {3, 9} {4, 6}",
            "Sum",
            Converter.DoubleToText(activeSolutions.Sum(s => Converter.TextToDouble(s.MinTime, 0)), "F2"),
            Converter.DoubleToText(activeSolutions.Sum(s => Converter.TextToDouble(s.LastTime, 0)), "F2"),
            Converter.DoubleToText(activeSolutions.Sum(s => Converter.TextToDouble(s.AverageTime, 0)), "F3"),
            Converter.IntToText(activeSolutions.Sum(s => s.ErrorsCount))));

        CtlText.Text = builder.ToString();
        CtlText.Background = Brushes.Lavender;
    }
}