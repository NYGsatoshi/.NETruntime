// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Xml;
using System.Xml.XPath;
using System.Xml.Xsl;

namespace MS.Internal.Xml.XPath
{
    internal sealed class StringFunctions : ValueQuery
    {
        private readonly Function.FunctionType _funcType;
        private readonly IList<Query> _argList;

        public StringFunctions(Function.FunctionType funcType, IList<Query> argList)
        {
            Debug.Assert(argList != null, "Use 'new Query[]{}' instead.");
            _funcType = funcType;
            _argList = argList;
        }
        private StringFunctions(StringFunctions other) : base(other)
        {
            _funcType = other._funcType;
            Query[] tmp = new Query[other._argList.Count];
            {
                for (int i = 0; i < tmp.Length; i++)
                {
                    tmp[i] = Clone(other._argList[i]);
                }
            }
            _argList = tmp;
        }

        public override void SetXsltContext(XsltContext context)
        {
            for (int i = 0; i < _argList.Count; i++)
            {
                _argList[i].SetXsltContext(context);
            }
        }

        public override object Evaluate(XPathNodeIterator nodeIterator) =>
            _funcType switch
            {
                Function.FunctionType.FuncString => toString(nodeIterator),
                Function.FunctionType.FuncConcat => Concat(nodeIterator),
                Function.FunctionType.FuncStartsWith => StartsWith(nodeIterator),
                Function.FunctionType.FuncContains => Contains(nodeIterator),
                Function.FunctionType.FuncSubstringBefore => SubstringBefore(nodeIterator),
                Function.FunctionType.FuncSubstringAfter => SubstringAfter(nodeIterator),
                Function.FunctionType.FuncSubstring => Substring(nodeIterator),
                Function.FunctionType.FuncStringLength => StringLength(nodeIterator),
                Function.FunctionType.FuncNormalize => Normalize(nodeIterator),
                Function.FunctionType.FuncTranslate => Translate(nodeIterator),
                _ => string.Empty,
            };

        internal static string toString(double num)
        {
            return num.ToString("R", NumberFormatInfo.InvariantInfo);
        }

        internal static string toString(bool b)
        {
            return b ? "true" : "false";
        }

        private string toString(XPathNodeIterator nodeIterator)
        {
            if (_argList.Count > 0)
            {
                object argVal = _argList[0].Evaluate(nodeIterator);

                switch (GetXPathType(argVal))
                {
                    case XPathResultType.NodeSet:
                        XPathNavigator? value = _argList[0].Advance();
                        return value != null ? value.Value : string.Empty;
                    case XPathResultType.String:
                        return (string)argVal;
                    case XPathResultType.Boolean:
                        return ((bool)argVal) ? "true" : "false";
                    case XPathResultType_Navigator:
                        return ((XPathNavigator)argVal).Value;
                    default:
                        Debug.Assert(GetXPathType(argVal) == XPathResultType.Number);
                        return toString((double)argVal);
                }
            }
            Debug.Assert(nodeIterator.Current != null);
            return nodeIterator.Current.Value;
        }

        public override XPathResultType StaticType
        {
            get
            {
                if (_funcType == Function.FunctionType.FuncStringLength)
                {
                    return XPathResultType.Number;
                }
                if (
                    _funcType == Function.FunctionType.FuncStartsWith ||
                    _funcType == Function.FunctionType.FuncContains
                )
                {
                    return XPathResultType.Boolean;
                }
                return XPathResultType.String;
            }
        }

        private string Concat(XPathNodeIterator nodeIterator)
        {
            int count = 0;
            StringBuilder s = new StringBuilder();
            while (count < _argList.Count)
            {
                s.Append(_argList[count++].Evaluate(nodeIterator).ToString());
            }
            return s.ToString();
        }

        private bool StartsWith(XPathNodeIterator nodeIterator)
        {
            Debug.Assert(_argList.Count > 1);
            string s1 = _argList[0].Evaluate(nodeIterator).ToString()!;
            string s2 = _argList[1].Evaluate(nodeIterator).ToString()!;
            return s1.StartsWith(s2, StringComparison.Ordinal);
        }

        private bool Contains(XPathNodeIterator nodeIterator)
        {
            Debug.Assert(_argList.Count > 1);
            string s1 = _argList[0].Evaluate(nodeIterator).ToString()!;
            string s2 = _argList[1].Evaluate(nodeIterator).ToString()!;
            return s1.Contains(s2);
        }

        private string SubstringBefore(XPathNodeIterator nodeIterator)
        {
            Debug.Assert(_argList.Count > 1);
            string s1 = _argList[0].Evaluate(nodeIterator).ToString()!;
            string s2 = _argList[1].Evaluate(nodeIterator).ToString()!;
            if (s2.Length == 0) { return s2; }
            int idx = s1.AsSpan().IndexOf(s2);
            return (idx < 1) ? string.Empty : s1.Substring(0, idx);
        }

        private string SubstringAfter(XPathNodeIterator nodeIterator)
        {
            Debug.Assert(_argList.Count > 1);
            string s1 = _argList[0].Evaluate(nodeIterator).ToString()!;
            string s2 = _argList[1].Evaluate(nodeIterator).ToString()!;
            if (s2.Length == 0) { return s1; }
            int idx = s1.AsSpan().IndexOf(s2);
            return (idx < 0) ? string.Empty : s1.Substring(idx + s2.Length);
        }

        private string Substring(XPathNodeIterator nodeIterator)
        {
            Debug.Assert(_argList.Count > 0);
            string str1 = _argList[0].Evaluate(nodeIterator).ToString()!;
            double num = XmlConvert.XPathRound(XmlConvert.ToXPathDouble(_argList[1].Evaluate(nodeIterator))) - 1;

            int characterCount = GetCharacterCount(str1);
            if (double.IsNaN(num) || characterCount <= num)
            {
                return string.Empty;
            }
            if (_argList.Count == 3)
            {
                double num1 = XmlConvert.XPathRound(XmlConvert.ToXPathDouble(_argList[2].Evaluate(nodeIterator)));
                if (double.IsNaN(num1))
                {
                    return string.Empty;
                }
                if (num < 0 || num1 < 0)
                {
                    num1 = num + num1;
                    // NOTE: condition is true for NaN
                    if (!(num1 > 0))
                    {
                        return string.Empty;
                    }
                    num = 0;
                }
                double maxlength = characterCount - num;
                if (num1 > maxlength)
                {
                    num1 = maxlength;
                }
                int start = (int)num;
                int length = (int)num1;
                if (characterCount == str1.Length)
                {
                    return str1.Substring(start, length);
                }
                int startOffset = AdvanceCharacters(str1, 0, start);
                int endOffset = AdvanceCharacters(str1, startOffset, length);
                return str1.Substring(startOffset, endOffset - startOffset);
            }
            if (num < 0)
            {
                num = 0;
            }
            int offset = characterCount == str1.Length ? (int)num : AdvanceCharacters(str1, 0, (int)num);
            return str1.Substring(offset);
        }

        private double StringLength(XPathNodeIterator nodeIterator)
        {
            if (_argList.Count > 0)
            {
                return GetCharacterCount(_argList[0].Evaluate(nodeIterator).ToString()!);
            }
            Debug.Assert(nodeIterator!.Current != null);
            return GetCharacterCount(nodeIterator.Current.Value);
        }

        // XPath counts Unicode characters rather than UTF-16 code units.
        // Preserve isolated surrogate code units in strings not obtained from XML.
        private static int GetCharacterWidth(string value, int offset) =>
            char.IsSurrogatePair(value, offset) ? 2 : 1;

        private static int GetCharacterCount(string value)
        {
            int offset = value.AsSpan().IndexOfAnyInRange('\uD800', '\uDBFF');
            int count = value.Length;
            if (offset >= 0)
            {
                for (; offset < value.Length;)
                {
                    int width = GetCharacterWidth(value, offset);
                    count -= width - 1;
                    offset += width;
                }
            }
            return count;
        }

        private static int AdvanceCharacters(string value, int offset, int count)
        {
            for (int i = 0; i < count; i++)
            {
                offset += GetCharacterWidth(value, offset);
            }
            return offset;
        }

        private string Normalize(XPathNodeIterator nodeIterator)
        {
            string value;
            if (_argList.Count > 0)
            {
                value = _argList[0].Evaluate(nodeIterator).ToString()!;
            }
            else
            {
                Debug.Assert(nodeIterator!.Current != null);
                value = nodeIterator.Current.Value;
            }
            int modifyPos = -1;
            char[] chars = value.ToCharArray();
            bool firstSpace = false; // Start false to trim the beginning

            for (int comparePos = 0; comparePos < chars.Length; comparePos++)
            {
                if (!XmlCharType.IsWhiteSpace(chars[comparePos]))
                {
                    firstSpace = true;
                    modifyPos++;
                    chars[modifyPos] = chars[comparePos];
                }
                else if (firstSpace)
                {
                    firstSpace = false;
                    modifyPos++;
                    chars[modifyPos] = ' ';
                }
            }

            // Trim end
            if (modifyPos > -1 && chars[modifyPos] == ' ')
                modifyPos--;

            return new string(chars, 0, modifyPos + 1);
        }

        private string Translate(XPathNodeIterator nodeIterator)
        {
            Debug.Assert(_argList.Count > 2);
            string value = _argList[0].Evaluate(nodeIterator).ToString()!;
            string mapFrom = _argList[1].Evaluate(nodeIterator).ToString()!;
            string mapTo = _argList[2].Evaluate(nodeIterator).ToString()!;
            if (value.Length == 0 || mapFrom.Length == 0)
            {
                return value;
            }
            if (value.AsSpan().IndexOfAnyInRange('\uD800', '\uDBFF') >= 0 ||
                mapFrom.AsSpan().IndexOfAnyInRange('\uD800', '\uDBFF') >= 0 ||
                mapTo.AsSpan().IndexOfAnyInRange('\uD800', '\uDBFF') >= 0)
            {
                return TranslateCharacters(value, mapFrom, mapTo);
            }

            int modifyPos = -1;
            char[] chars = value.ToCharArray();

            for (int comparePos = 0; comparePos < chars.Length; comparePos++)
            {
                int index = mapFrom.IndexOf(chars[comparePos]);
                if (index != -1)
                {
                    if (index < mapTo.Length)
                    {
                        modifyPos++;
                        chars[modifyPos] = mapTo[index];
                    }
                }
                else
                {
                    modifyPos++;
                    chars[modifyPos] = chars[comparePos];
                }
            }

            return new string(chars, 0, modifyPos + 1);
        }

        private static int GetCharacterValue(string value, int offset, int width) =>
            width == 2 ? char.ConvertToUtf32(value[offset], value[offset + 1]) : value[offset];

        private static string TranslateCharacters(string value, string mapFrom, string mapTo)
        {
            // Store UTF-16 offsets into mapTo, with -1 indicating removal.
            // The first occurrence of a character in mapFrom determines its mapping.
            var map = new Dictionary<int, int>();
            int toOffset = 0;
            for (int fromOffset = 0; fromOffset < mapFrom.Length;)
            {
                int width = GetCharacterWidth(mapFrom, fromOffset);
                int character = GetCharacterValue(mapFrom, fromOffset, width);
                map.TryAdd(character, toOffset < mapTo.Length ? toOffset : -1);
                fromOffset += width;
                if (toOffset < mapTo.Length)
                {
                    toOffset += GetCharacterWidth(mapTo, toOffset);
                }
            }

            var result = new StringBuilder(value.Length);
            for (int offset = 0; offset < value.Length;)
            {
                int width = GetCharacterWidth(value, offset);
                int character = GetCharacterValue(value, offset, width);
                if (!map.TryGetValue(character, out int replacementOffset))
                {
                    result.Append(value, offset, width);
                }
                else if (replacementOffset >= 0)
                {
                    result.Append(mapTo, replacementOffset, GetCharacterWidth(mapTo, replacementOffset));
                }
                offset += width;
            }
            return result.ToString();
        }

        public override XPathNodeIterator Clone() { return new StringFunctions(this); }
    }
}
