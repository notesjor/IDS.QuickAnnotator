using System.Text;
using CorpusExplorer.Sdk.Ecosystem;
using CorpusExplorer.Sdk.Model.Adapter.Corpus;
using CorpusExplorer.Sdk.Model.Extension;
using CorpusExplorer.Sdk.Utils.Filter.Abstract;
using CorpusExplorer.Sdk.Utils.Filter.Queries;

namespace IDS.QuickAnnotator.FastPreSampler
{
  internal class Program
  {
    private static Dictionary<string, Counter> _queries;
    private static object _lock = new object();
    private static Random _rnd = new Random();

    private class Counter
    {
      public int ByCorpus { get; set; }
      public int Total { get; set; }
    }

    static void Main(string[] args)
    {
      if (args.Length != 3)
      {
        Console.WriteLine("Usage: FastPreSampler <input> <conf-file> <output>");
        return;
      }

      var input = args[0];
      var file = args[1];
      var output = args[2];

      var corpora = LoadRandomCorpora(input);
      _queries = LoadSampleConfig(file);

      foreach (var k in _queries.Keys)
      {
        var path = Path.Combine(output, k);
        if (!Directory.Exists(path))
          Directory.CreateDirectory(path);
      }

      CorpusExplorerEcosystem.InitializeMinimal();

      Parallel.ForEach(corpora, new ParallelOptions { MaxDegreeOfParallelism = 20 }, c =>
      {
        var queries = GenerateQueries();
        if (queries.Count == 0)
          return;

        var corpus = CorpusAdapterWriteDirect.Create(c);

        var corpusSelection = corpus.ToSelection();

        foreach (var query in queries)
        {
          var querySelection = corpusSelection.CreateTemporary(query.Value);
          var guids = querySelection.DocumentGuids.ToArray();
          if (guids.Length == 0)
            continue;

          int rounds;
          lock (_lock)
            rounds = _queries[query.Key].ByCorpus;

          var targetDir = Path.Combine(output, query.Key);

          for (var i = 0; i < rounds; i++)
          {
            lock (_lock)
            {
              if (_queries[query.Key].Total < 1)
                break;

              var randomGuid = guids[_rnd.Next(guids.Length)];
              _queries[query.Key].Total--;

              var targetFile = Path.Combine(targetDir, $"{randomGuid}.cec6");
              var selectedDoc = querySelection.CreateTemporary([randomGuid]);
              selectedDoc.ToCorpus().Save(targetFile, false);
            }
          }
        }
      });
    }

    private static Dictionary<string, AbstractFilterQuery> GenerateQueries()
    {
      lock (_lock)
      {
        var res = new Dictionary<string, AbstractFilterQuery>();
        foreach (var x in _queries)
        {
          if (x.Value.Total < 1)
            continue;

          if (x.Key.Contains(" "))
            res.Add(x.Key, new FilterQuerySingleLayerExactPhrase { LayerDisplayname = "Wort", LayerQueries = x.Key.Split(' ') });
          else
            res.Add(x.Key, new FilterQuerySingleLayerAnyMatch { LayerDisplayname = "Wort", LayerQueries = [x.Key] });
        }
        return res;
      }
    }

    private static List<string> LoadRandomCorpora(string input)
    {
      var files = Directory.GetFiles(input, "*.cec6", SearchOption.AllDirectories).ToList();
      return RandomizeList(RandomizeList(files));
    }

    private static List<string> RandomizeList(List<string> list)
    {
      return list.OrderBy(x => _rnd.Next()).ToList();
    }

    private static Dictionary<string, Counter> LoadSampleConfig(string file)
    {
      var lines = File.ReadAllLines(file, Encoding.UTF8);
      var config = new Dictionary<string, Counter>();
      foreach (var line in lines)
      {
        var parts = line.Split('\t');
        if (parts.Length == 3)
        {
          config[parts[0]] = new Counter { ByCorpus = int.Parse(parts[1]), Total = int.Parse(parts[2]) };
        }
      }
      return config;
    }
  }
}
