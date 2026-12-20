using System;
using System.IO;
using System.Text;
using System.Collections.Generic;
using System.Globalization;

public delegate void LineProcessedHandler(int lineNumber, string rawLine, bool isValid, string message);

public class Station
{
    public string Name { get; set; }
    public double Longitude { get; set; }
    public double Latitude { get; set; }
    public double Precipitation { get; set; }

    public override string ToString()
    {
        return string.Format(CultureInfo.InvariantCulture,
            "{0},{1},{2},{3}",
            Name, Longitude, Latitude, Precipitation);
    }
}

public class StationAnalyzer
{
    public event LineProcessedHandler LineProcessed;

    public List<Station> ValidStations { get; private set; }
    public int TotalLines { get; private set; }
    public int ValidCount { get; private set; }
    public int ErrorCount { get; private set; }
    public int SkippedCount { get; private set; }
    public List<string> Warnings { get; private set; }
    public double AveragePrecipitation { get; private set; }
    public Station MaxStation { get; private set; }

    public StationAnalyzer()
    {
        ValidStations = new List<Station>();
        Warnings = new List<string>();
    }

    protected virtual void OnLineProcessed(int lineNumber, string rawLine, bool isValid, string message)
    {
        if (LineProcessed != null)
        {
            LineProcessed(lineNumber, rawLine, isValid, message);
        }
    }

    public bool Analyze(string filePath)
    {
        ValidStations.Clear();
        Warnings.Clear();
        TotalLines = 0;
        ValidCount = 0;
        ErrorCount = 0;
        SkippedCount = 0;
        AveragePrecipitation = 0;
        MaxStation = null;

        double precipSum = 0;

        try
        {
            using (StreamReader sr = new StreamReader(filePath, Encoding.UTF8))
            {
                string line;
                int lineNo = 0;

                while ((line = sr.ReadLine()) != null)
                {
                    lineNo++;
                    TotalLines++;

                    string trimmed = line.Trim();

                    if (string.IsNullOrEmpty(trimmed))
                    {
                        SkippedCount++;
                        OnLineProcessed(lineNo, line, false, "跳过空行");
                        continue;
                    }

                    if (trimmed.StartsWith("#"))
                    {
                        SkippedCount++;
                        OnLineProcessed(lineNo, line, false, "跳过注释行");
                        continue;
                    }

                    string[] parts = trimmed.Split(',');
                    if (parts.Length < 4)
                    {
                        ErrorCount++;
                        string msg = string.Format("第{0}行字段不足4段，已跳过：{1}", lineNo, trimmed);
                        Warnings.Add(msg);
                        OnLineProcessed(lineNo, line, false, msg);
                        continue;
                    }

                    string name = parts[0].Trim();
                    string lonStr = parts[1].Trim();
                    string latStr = parts[2].Trim();
                    string preStr = parts[3].Trim();

                    if (string.IsNullOrEmpty(name))
                    {
                        ErrorCount++;
                        string msg = string.Format("第{0}行站名为空，已跳过：{1}", lineNo, trimmed);
                        Warnings.Add(msg);
                        OnLineProcessed(lineNo, line, false, msg);
                        continue;
                    }

                    double lon, lat, pre;
                    bool okLon = double.TryParse(lonStr, NumberStyles.Float, CultureInfo.InvariantCulture, out lon);
                    bool okLat = double.TryParse(latStr, NumberStyles.Float, CultureInfo.InvariantCulture, out lat);
                    bool okPre = double.TryParse(preStr, NumberStyles.Float, CultureInfo.InvariantCulture, out pre);

                    if (!okLon || !okLat || !okPre)
                    {
                        ErrorCount++;
                        string msg = string.Format("第{0}行数字解析失败，已跳过：{1}", lineNo, trimmed);
                        Warnings.Add(msg);
                        OnLineProcessed(lineNo, line, false, msg);
                        continue;
                    }

                    Station st = new Station();
                    st.Name = name;
                    st.Longitude = lon;
                    st.Latitude = lat;
                    st.Precipitation = pre;

                    ValidStations.Add(st);
                    ValidCount++;
                    precipSum += pre;

                    OnLineProcessed(lineNo, line, true, "解析成功");
                }
            }
        }
        catch (FileNotFoundException)
        {
            Console.WriteLine("错误：文件不存在，请检查路径：" + filePath);
            return false;
        }
        catch (DirectoryNotFoundException)
        {
            Console.WriteLine("错误：文件所在目录不存在：" + filePath);
            return false;
        }
        catch (UnauthorizedAccessException)
        {
            Console.WriteLine("错误：没有权限访问该文件。");
            return false;
        }
        catch (IOException ex)
        {
            Console.WriteLine("错误：文件读写失败：" + ex.Message);
            return false;
        }

        if (ValidCount > 0)
        {
            AveragePrecipitation = precipSum / ValidCount;
            MaxStation = ValidStations[0];
            for (int i = 1; i < ValidStations.Count; i++)
            {
                if (ValidStations[i].Precipitation > MaxStation.Precipitation)
                {
                    MaxStation = ValidStations[i];
                }
            }
        }

        return true;
    }

    public bool WriteSortedResult(string outputPath)
    {
        try
        {
            ValidStations.Sort(delegate (Station a, Station b)
            {
                return b.Precipitation.CompareTo(a.Precipitation);
            });

            using (StreamWriter sw = new StreamWriter(outputPath, false, Encoding.UTF8))
            {
                foreach (Station st in ValidStations)
                {
                    sw.WriteLine(st.ToString());
                }
            }
            return true;
        }
        catch (IOException ex)
        {
            Console.WriteLine("错误：写入结果文件失败：" + ex.Message);
            return false;
        }
    }
}

class Program
{
    static void Main()
    {
        // 1. 优先在 exe 所在目录（bin\Debug\net10.0）找 station.txt
        string exeDir = AppContext.BaseDirectory;
        string inputPath = Path.Combine(exeDir, "station.txt");

        // 2. 如果输出目录没有，再回退到项目根目录找
        if (!File.Exists(inputPath))
        {
            string rootCandidate = Path.GetFullPath(Path.Combine(exeDir, @"..\..\..\station.txt"));
            if (File.Exists(rootCandidate))
            {
                inputPath = rootCandidate;
            }
        }

        // 输出文件直接写到 exe 所在目录
        string outputPath = Path.Combine(exeDir, "result.txt");

        Console.WriteLine("正在读取：" + inputPath);

        StationAnalyzer analyzer = new StationAnalyzer();
        analyzer.LineProcessed += delegate (int lineNo, string raw, bool isValid, string msg)
        {
            string tag = isValid ? "[有效]" : "[跳过/警告]";
            Console.WriteLine("第{0}行 {1} {2}", lineNo, tag, msg);
        };

        if (!analyzer.Analyze(inputPath))
        {
            return;
        }

        Console.WriteLine("----------------------------------------");
        Console.WriteLine("总行数：{0}", analyzer.TotalLines);
        Console.WriteLine("有效站数：{0}", analyzer.ValidCount);
        Console.WriteLine("错误行数：{0}", analyzer.ErrorCount);
        Console.WriteLine("跳过空行/注释行数：{0}", analyzer.SkippedCount);
        Console.WriteLine("平均年降水量：{0:F2} mm", analyzer.AveragePrecipitation);

        if (analyzer.MaxStation != null)
        {
            Console.WriteLine("年降水量最大站：{0}（{1} mm）",
                analyzer.MaxStation.Name,
                analyzer.MaxStation.Precipitation);
        }
        else
        {
            Console.WriteLine("没有有效站点数据。");
        }

        if (analyzer.Warnings.Count > 0)
        {
            Console.WriteLine("警告列表：");
            foreach (string w in analyzer.Warnings)
            {
                Console.WriteLine("  " + w);
            }
        }

        if (analyzer.WriteSortedResult(outputPath))
        {
            Console.WriteLine("有效站已按降水量从大到小写入：");
            Console.WriteLine(outputPath);
        }
    }
}