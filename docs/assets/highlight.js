/* Syntax highlighting for the docs' code blocks, applied at load from their text.
   The HTML stays plain text on purpose: scripts/check-doc-snippets.sh builds the C# blocks from it
   and scripts/gen-llms.cs turns the pages into Markdown. Every page with code includes this file.

   Each language is an ordered list of [class, pattern]; the first alternative that matches wins.
   A null class keeps the match plain (it only stops a later rule from matching inside it).
   Tokens are built with textContent, never innerHTML. Existing <span class="c"> comments are kept. */
(function () {
  'use strict';

  var csKeywords = 'abstract and as async await base bool break byte case catch char class const ' +
    'continue decimal default delegate do double else enum event explicit extern false file finally ' +
    'fixed float for foreach get if implicit in init int interface internal is lock long nameof ' +
    'namespace new not null object operator or out override params private protected public readonly ' +
    'record ref required return sbyte scoped sealed set short static string struct switch this throw ' +
    'true try typeof uint ulong union ushort using var virtual void volatile when where while with yield';

  var STR = '"(?:[^"\\\\\\n]|\\\\.)*"';
  var LANGS = {
    cs: [
      ['c', '\\/\\/[^\\n]*|\\/\\*[\\s\\S]*?\\*\\/'],
      ['hl-d', '^#[:!][^\\n]*'],
      ['hl-s', '\\$?@"(?:[^"]|"")*"|\\$?' + STR + "|'(?:[^'\\\\\\n]|\\\\.)'"],
      ['hl-k', '\\b(?:' + csKeywords.split(' ').join('|') + ')\\b'],
      ['hl-n', '\\b\\d[\\d_]*(?:\\.\\d+)?[fdmlu]*\\b'],
      [null, '(?<=\\.)[A-Z]\\w*'],
      ['hl-t', '\\b[A-Z]\\w*'],
      [null, '[A-Za-z_]\\w*']
    ],
    sh: [
      ['c', '(?<=^|\\s)#[^\\n]*'],
      ['hl-s', STR + "|'[^']*'"],
      ['hl-k', '^[ \\t]*[\\w./-]+'],
      ['hl-n', '\\$\\w+|\\$\\{[^}]*\\}'],
      ['hl-t', '(?<=\\s)--?[\\w-]+']
    ],
    yaml: [
      ['c', '(?<=^|\\s)#[^\\n]*'],
      ['hl-k', '(?<=^[ \\t]*(?:- )?)[\\w.-]+(?=:(?:\\s|$))'],
      ['hl-s', STR + "|'[^']*'"],
      ['hl-n', '\\b\\d+(?:\\.\\d+)?\\b']
    ]
  };
  var RULES = {};
  Object.keys(LANGS).forEach(function (name) {
    RULES[name] = {
      classes: LANGS[name].map(function (r) { return r[0]; }),
      re: new RegExp(LANGS[name].map(function (r) { return '(' + r[1] + ')'; }).join('|'), 'gm')
    };
  });

  // Labelled blocks name their language; unlabelled ones (API signatures, landing cards) are C#.
  // Output and Layout blocks have no entry and stay plain.
  var BY_LABEL = { 'build.cs': 'cs', 'C#': 'cs', Shell: 'sh', 'GitHub Actions': 'yaml' };
  function languageOf(pre) {
    var label = pre.getAttribute('data-label');
    if (label === null) return 'cs';
    return label.indexOf('Example') === 0 ? 'cs' : BY_LABEL[label];
  }

  function tokenize(text, rules) {
    var out = document.createDocumentFragment(), last = 0, m;
    rules.re.lastIndex = 0;
    while ((m = rules.re.exec(text)) !== null) {
      if (m[0] === '') { rules.re.lastIndex++; continue; }
      var i = 1;
      while (m[i] === undefined) i++;
      var cls = rules.classes[i - 1];
      if (!cls) continue;
      if (m.index > last) out.appendChild(document.createTextNode(text.slice(last, m.index)));
      var span = document.createElement('span');
      span.className = cls;
      span.textContent = m[0];
      out.appendChild(span);
      last = m.index + m[0].length;
    }
    if (last < text.length) out.appendChild(document.createTextNode(text.slice(last)));
    return out;
  }

  function highlight(pre) {
    var rules = RULES[languageOf(pre)];
    if (!rules) return;
    var walker = document.createTreeWalker(pre, NodeFilter.SHOW_TEXT), nodes = [], n;
    while ((n = walker.nextNode())) {
      if (!n.parentNode.closest('.c')) nodes.push(n);
    }
    nodes.forEach(function (node) { node.replaceWith(tokenize(node.nodeValue, rules)); });
  }

  function run() { document.querySelectorAll('pre').forEach(highlight); }
  if (document.readyState === 'loading') document.addEventListener('DOMContentLoaded', run);
  else run();
})();
