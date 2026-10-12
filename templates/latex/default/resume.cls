%%%%%%%%%%%%%%%%%%%%%%%%%%%%%%%%%%%%%%%%%
% Medium Length Professional CV - RESUME CLASS FILE
%
% This template has been downloaded from:
% http://www.LaTeXTemplates.com
%
% This class file defines the structure and design of the template.
%
% Original header:
% Copyright (C) 2010 by Trey Hunner
%
% Copying and distribution of this file, with or without modification,
% are permitted in any medium without royalty provided the copyright
% notice and this notice are preserved. This file is offered as-is,
% without any warranty.
%
% Created by Trey Hunner and modified by www.LaTeXTemplates.com
%
% Modified for CV Accelerator: A4 paper, XeTeX + fontspec (CMU Serif from the
% Tectonic bundle), real spaces in the PDF text layer, no hyphenation, ragged-right
% text, fractional font size and all layout parameters set from the document
% (cv.tex.scriban), ATS-friendly skills and job commands.
%
%%%%%%%%%%%%%%%%%%%%%%%%%%%%%%%%%%%%%%%%%

\ProvidesClass{resume}[2026/10/12 v2.0 Resume class (CV Accelerator)]

\LoadClass[11pt,a4paper]{article}

\usepackage[parfill]{parskip} % Remove paragraph indentation
\usepackage{ifthen} % Required for ifthenelse statements

%----------------------------------------------------------------------------------------
%	FONT AND TEXT LAYER (ATS: extractable text with real spaces, no hyphenation)
%----------------------------------------------------------------------------------------

% CMU Serif (Computer Modern Unicode) by file name from the Tectonic bundle: deterministic, no system fonts.
% Same design as Latin Modern, but also covers Cyrillic (Latin Modern has no Cyrillic glyphs).
\RequirePackage{fontspec}
\setmainfont{cmunrm}[Extension=.otf, BoldFont=cmunbx, ItalicFont=cmunti, BoldItalicFont=cmunbi]

\XeTeXinterwordspaceshaping=2 % Emit real space glyphs between words
\frenchspacing

% No hyphenation: ATS must see whole keywords
\hyphenpenalty=10000
\exhyphenpenalty=10000

% \setresumefontsize{<size pt>}{<baselineskip pt>}: fractional \normalsize, applied immediately
\newcommand{\setresumefontsize}[2]{%
  \renewcommand{\normalsize}{%
    \@setfontsize\normalsize{#1pt}{#2pt}%
    \abovedisplayskip 10\p@ \@plus2\p@ \@minus5\p@
    \abovedisplayshortskip \z@ \@plus3\p@
    \belowdisplayshortskip 6\p@ \@plus3\p@ \@minus3\p@
    \belowdisplayskip \abovedisplayskip
    \let\@listi\@listI}%
  \normalsize
}

\usepackage{hyperref}
\hypersetup{
    colorlinks=true,
    linkcolor=blue,
    filecolor=magenta,
    urlcolor=blue,
}

\pagestyle{empty} % Suppress page numbers

%----------------------------------------------------------------------------------------
%	LAYOUT PARAMETERS (set with \setlength in the document preamble)
%----------------------------------------------------------------------------------------

\newcommand{\namesize}{\LARGE} % Size of the name at the top of the document

\newlength{\resumenameskip}        \setlength{\resumenameskip}{6pt}        % After the name
\newlength{\resumeaddressskip}     \setlength{\resumeaddressskip}{3pt}     % After each address line
\newlength{\resumesectionskip}     \setlength{\resumesectionskip}{6pt}     % Before each section
\newlength{\resumesectionlineskip} \setlength{\resumesectionlineskip}{6pt} % Above the section rule
\newlength{\resumebulletsep}       \setlength{\resumebulletsep}{-3pt}      % \itemsep inside rBullets
\newlength{\resumejobskip}         \setlength{\resumejobskip}{0pt}         % After each bullet list
\newlength{\resumeparskip}         \setlength{\resumeparskip}{6.8pt}       % \parskip of the document

\newcommand{\nameskip}{\vspace{\resumenameskip}}
\newcommand{\addressskip}{\vspace{\resumeaddressskip}}
\newcommand{\sectionskip}{\vspace{\resumesectionskip}}
\newcommand{\sectionlineskip}{\vspace{\resumesectionlineskip}}
\newcommand{\bulletsep}{\resumebulletsep}
\newcommand{\jobskip}{\resumejobskip}

% Applied at \begin{document} so that the parskip package cannot override the value,
% and ragged-right text without hyphenation (\\ keeps its "new line" meaning).
\AtBeginDocument{%
  \setlength{\parskip}{\resumeparskip}%
  \raggedright
  \let\\\@normalcr
}

%----------------------------------------------------------------------------------------
%	HEADINGS COMMANDS: Commands for printing name and address
%----------------------------------------------------------------------------------------

\def\name#1{\def\@name{#1}} % Defines the \name command to set name
\def\@name{} % Sets \@name to empty by default

\def\addressSep{$\diamond$} % Set default address separator to a diamond

% One, two or three address lines, printed in the order they are given
\let\@addressone\relax
\let\@addresstwo\relax
\let\@addressthree\relax

\def\address#1{%
  \@ifundefined{@addressone}{%
    \def\@addressone{#1}%
  }{%
  \@ifundefined{@addresstwo}{%
    \def\@addresstwo{#1}%
  }{%
    \def\@addressthree{#1}%
  }}%
}

% \printaddress is used to style an address line (given as input)
\def\printaddress#1{%
  \begingroup
    \def\\{\addressSep\ }%
    \centerline{#1}%
  \endgroup
  \par
  \addressskip
}

% \printname is used to print the name as a page header
\def\printname{%
  \begingroup
    \centerline{\namesize\bfseries\MakeUppercase{\@name}}%
  \endgroup
  \par
  \nameskip
}

%----------------------------------------------------------------------------------------
%	PRINT THE HEADING LINES
%----------------------------------------------------------------------------------------

\let\ori@document=\document
\renewcommand{\document}{%
  \ori@document  % Begin document
  \printname % Print the name specified with \name
  \@ifundefined{@addressone}{}{% Print the first address if specified
    \printaddress{\@addressone}}%
  \@ifundefined{@addresstwo}{}{% Print the second address if specified
    \printaddress{\@addresstwo}}%
  \@ifundefined{@addressthree}{}{% Print the third address if specified
    \printaddress{\@addressthree}}%
}

%----------------------------------------------------------------------------------------
%	SECTION FORMATTING
%----------------------------------------------------------------------------------------

% Defines the rSection environment for the large sections within the CV
\newenvironment{rSection}[1]{ % 1 input argument - section name
  \sectionskip
  \MakeUppercase{{\bfseries #1}} % Section title
  \sectionlineskip
  \hrule % Horizontal line
  \begin{list}{}{ % List for each individual item in the section
    \setlength{\leftmargin}{0em} % Margin within the section
  }
  \item[]
}{
  \end{list}
}

%----------------------------------------------------------------------------------------
%	SKILLS FORMATTING (plain text lines instead of a table: tables parse badly in ATS)
%----------------------------------------------------------------------------------------

% \rSkill{category}{comma-separated list}
\newcommand{\rSkill}[2]{\textbf{#1:} #2\par}

%----------------------------------------------------------------------------------------
%	WORK EXPERIENCE FORMATTING
%----------------------------------------------------------------------------------------

% \rJob{job title}{dates}{company}{location}{one-line description (may be empty)}
\newcommand{\rJob}[5]{%
  \textbf{#1} \hfill #2\\
  #3 \hfill \textit{#4}%
  \ifthenelse{\equal{#5}{}}{}{\\ \textit{#5}}%
}

% Bullet list of achievements for a job
\newenvironment{rBullets}{%
  \begin{itemize}
    \setlength{\itemsep}{\bulletsep}%
}{%
  \end{itemize}
  \vspace{\jobskip}%
}
