using System.Diagnostics;
using System;
using System.Collections;

namespace KinnectSignLang
{

		/// <summary>
		/// Dynamic Time Warping nearest neighbour sequence comparison class.
		/// </summary>
		internal class DtwSignRecognizer: System.Object {
			/// <summary>
			/// Initializes a new instance of the DtwSignRecognizer class
			/// First DTW constructor
			/// </summary>
			/// <param name="dim">Vector size</param>
			/// <param name="threshold">Maximum distance between the last observations of each sequence</param>
			/// <param name="firstThreshold">Minimum threshold</param>
			public DtwSignRecognizer(int dim, double threshold, double firstThreshold, double minLen) {
				_dimension = dim;
				_sequences = new ArrayList();
				_labels = new ArrayList();
				_globalThreshold = threshold;
				_firstThreshold = firstThreshold;
				_maxSlope = int.MaxValue;
				_minimumLength = minLen;
			}

			/// <summary>
			/// Initializes a new instance of the DtwSignRecognizer class
			/// Second DTW constructor
			/// </summary>
			/// <param name="dim">Vector size</param>
			/// <param name="threshold">Maximum distance between the last observations of each sequence</param>
			/// <param name="firstThreshold">Minimum threshold</param>
			/// <param name="ms">Maximum vertical or horizontal steps in a row</param>
			public DtwSignRecognizer(int dim, double threshold, double firstThreshold, int ms, double minLen) {
				_dimension = dim;
				_sequences = new ArrayList();
				_labels = new ArrayList();
				_globalThreshold = threshold;
				_firstThreshold = firstThreshold;
				_maxSlope = ms;
				_minimumLength = minLen;
			}

			/// <summary>
			/// Size of obeservations vectors.
			/// </summary>
			private readonly int _dimension;

			/// <summary>
			/// Maximum distance between the last observations of each sequence.
			/// </summary>
			private readonly double _firstThreshold;

			/// <summary>
			/// Maximum DTW distance between an example and a sequence being classified.
			/// </summary>
			private readonly double _globalThreshold;

			/// <summary>
			/// The sign names. Index matches that of the sequences array in _sequences
			/// </summary>
            private readonly ArrayList _labels;

            public ArrayList Labels
            {
                get { return _labels; }
            } 


			/// <summary>
			/// Maximum vertical or horizontal steps in a row.
			/// </summary>
			private readonly int _maxSlope;

			/// <summary>
			/// Minimum length of a sign before it can be recognised
			/// </summary>
			private readonly double _minimumLength;

			/// <summary>
			/// The recorded sign sequences
			/// </summary>
            private readonly ArrayList _sequences;

            public ArrayList Sequences
            {
                get { return _sequences; }
            } 


			/// <summary>
			/// Add a seqence with a label to the known sequences library.
			/// The sign MUST start on the first observation of the sequence and end on the last one.
			/// Sequences may have different lengths.
			/// </summary>
			/// <param name="seq">The sequence</param>
			/// <param name="lab">Sequence name</param>
			public void AddOrUpdate(ArrayList seq, string lab) {
				// First we check whether there is already a recording for this label. If so overwrite it, otherwise add a new entry
				int existingIndex = -1;

				for (int i = 0; i < _labels.Count; i++)
				{
						if ((string)_labels[i] == lab)
						{
								existingIndex = i;
						}
				}

				// If we have a match then remove the entries at the existing index to avoid duplicates. We will add the new entries later anyway
				if (existingIndex >= 0)
				{
						_sequences.RemoveAt(existingIndex);
						_labels.RemoveAt(existingIndex);
				}

				// Add the new entries
				_sequences.Add(seq);
				_labels.Add(lab);
			}

			/// <summary>
			/// Compute the min DTW distance between seq2 and all possible endings of seq1.
			/// </summary>
			/// <param name="seq1">The first array of sequences to compare</param>
			/// <param name="seq2">The second array of sequences to compare</param>
			/// <returns>The best match</returns>
			public double Dtw(ArrayList seq1, ArrayList seq2) {
				// Init
				var seq1R = new ArrayList(seq1);
				seq1R.Reverse();
				var seq2R = new ArrayList(seq2);
				seq2R.Reverse();
				var tab = new double[seq1R.Count + 1, seq2R.Count + 1];
				var slopeI = new int[seq1R.Count + 1, seq2R.Count + 1];
				var slopeJ = new int[seq1R.Count + 1, seq2R.Count + 1];

				for (int i = 0; i < seq1R.Count + 1; i++)
				{
						for (int j = 0; j < seq2R.Count + 1; j++)
						{
								tab[i, j] = double.PositiveInfinity;
								slopeI[i, j] = 0;
								slopeJ[i, j] = 0;
						}
				}

				tab[0, 0] = 0;

				// Dynamic computation of the DTW matrix.
				for (int i = 1; i < seq1R.Count + 1; i++)
				{
						for (int j = 1; j < seq2R.Count + 1; j++)
						{
								if (tab[i, j - 1] < tab[i - 1, j - 1] && tab[i, j - 1] < tab[i - 1, j] &&
										slopeI[i, j - 1] < _maxSlope)
								{
										tab[i, j] = Dist2((double[])seq1R[i - 1], (double[])seq2R[j - 1]) + tab[i, j - 1];
										slopeI[i, j] = slopeJ[i, j - 1] + 1;
										slopeJ[i, j] = 0;
								}
								else if (tab[i - 1, j] < tab[i - 1, j - 1] && tab[i - 1, j] < tab[i, j - 1] &&
												 slopeJ[i - 1, j] < _maxSlope)
								{
										tab[i, j] = Dist2((double[])seq1R[i - 1], (double[])seq2R[j - 1]) + tab[i - 1, j];
										slopeI[i, j] = 0;
										slopeJ[i, j] = slopeJ[i - 1, j] + 1;
								}
								else
								{
										tab[i, j] = Dist2((double[])seq1R[i - 1], (double[])seq2R[j - 1]) + tab[i - 1, j - 1];
										slopeI[i, j] = 0;
										slopeJ[i, j] = 0;
								}
						}
				}

				// Find best between seq2 and an ending (postfix) of seq1.
				double bestMatch = double.PositiveInfinity;
				for (int i = 1; i < (seq1R.Count + 1) - _minimumLength; i++)
				{
						if (tab[i, seq2R.Count] < bestMatch)
						{
								bestMatch = tab[i, seq2R.Count];
						}
				}

				return bestMatch;
			}

			/// <summary>
			/// Recognize sign in the given sequence.
			/// It will always assume that the sign ends on the last observation of that sequence.
			/// If the distance between the last observations of each sequence is too great, or if the overall DTW distance between
			/// the two sequence is too great, no sign will be recognized.
			/// </summary>
			/// <param name="seq">The sequence to recognise</param>
			/// <returns>The recognised sign name</returns>
			public string Recognize(ArrayList seq) {
				double minDist = double.PositiveInfinity;
				string classification = "__UNKNOWN";
				for (int i = 0; i < _sequences.Count; i++)
				{
						var example = (ArrayList)_sequences[i];
						////Debug.WriteLine(Dist2((double[]) seq[seq.Count - 1], (double[]) example[example.Count - 1]));
						if (Dist2((double[])seq[seq.Count - 1], (double[])example[example.Count - 1]) < _firstThreshold)
						{
								double d = Dtw(seq, example) / example.Count;
								if (d < minDist)
								{
										minDist = d;
										classification = (string)_labels[i];
								}
						}
				}

				return (minDist < _globalThreshold ? classification : "__UNKNOWN") + " " /*+minDist.ToString()*/;
			}

			/// <summary>
			/// Computes a 2-distance between two observations. (aka Euclidian distance).
			/// </summary>
			/// <param name="a">Point a (double)</param>
			/// <param name="b">Point b (double)</param>
			/// <returns>Euclidian distance between the two points</returns>
			private double Dist2(double[] a, double[] b) {
				double d = 0;
				for (int i = 0; i < _dimension; i++)
				{
						d += Math.Pow(a[i] - b[i], 2);
				}

				return Math.Sqrt(d);
			}
		}
}
