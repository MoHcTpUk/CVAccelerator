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
% Modified for CV Accelerator: A4 paper, font size as class option,
% layout parameters as macros, ATS-friendly skills and job commands.
%
% ATS rules this class follows (compile with XeTeX / Tectonic):
%   - single column, no tables, no graphics, no icons, no header/footer;
%   - Unicode OTF font, real space glyphs, no hyphenation: the text layer
%     extracts as whole words in reading order;
%   - plain-text separators (|) instead of math symbols;
%   - standard section names are chosen in the document (Summary, Work Experience,
%     Skills, Education).
%
%%%%%%%%%%%%%%%%%%%%%%%%%%%%%%%%%%%%%%%%%

\ProvidesClass{resume}[2026/10/13 v1.1 Resume class (ATS)]

% Font size is a class option: \documentclass[10pt]{resume} (default 11pt)
\def\resume@fontsize{11pt}
\DeclareOption{10pt}{\def\resume@fontsize{10pt}}
\DeclareOption{11pt}{\def\resume@fontsize{11pt}}
\DeclareOption{12pt}{\def\resume@fontsize{12pt}}
\ProcessOptions\relax

\edef\resume@loadclass{\noexpand\LoadClass[\resume@fontsize,a4paper]{article}}
\resume@loadclass

\usepackage[parfill]{parskip} % Remove paragraph indentation
\usepackage{ifthen} % Required for ifthenelse statements

%----------------------------------------------------------------------------------------
%	FONT AND TEXT LAYER (ATS: extractable text with real spaces, no hyphenation)
%----------------------------------------------------------------------------------------

% CMU Serif (Computer Modern Unicode) by file name from the Tectonic bundle: deterministic,
% no system fonts, full Unicode mapping (no broken "fi"/"fl" ligatures in extracted text).
\RequirePackage{fontspec}
\setmainfont{cmunrm}[Extension=.otf, BoldFont=cmunbx, ItalicFont=cmunti, BoldItalicFont=cmunbi]

\XeTeXinterwordspaceshaping=2 % Emit real space glyphs between words
\frenchspacing

% No hyphenation: ATS must see whole keywords ("Kubernetes", not "Kuber-netes")
\hyphenpenalty=10000
\exhyphenpenalty=10000

% Ragged-right text (no stretched spaces); \\ keeps its "new line" meaning
\AtBeginDocument{%
  \raggedright
  \let\\\@normalcr
}

\usepackage{hyperref}
\hypersetup{
    colorlinks=true,
    linkcolor=black,
    filecolor=black,
    urlcolor=black, % Links look like plain text: printed and parsed identically
    pdflang={en},
    pdfdisplaydoctitle=true,
}

\pagestyle{empty} % Suppress page numbers

%----------------------------------------------------------------------------------------
%	LAYOUT PARAMETERS (override with \renewcommand in the document preamble)
%----------------------------------------------------------------------------------------

\newcommand{\namesize}{\LARGE} % Size of the name at the top of the document
\newcommand{\nameskip}{\medskip} % The space after your name at the top
\newcommand{\addressskip}{\smallskip} % The space between the address (or phone/email) lines
\newcommand{\sectionskip}{\medskip} % The space before each section
\newcommand{\sectionlineskip}{\medskip} % The space above the horizontal line for each section
\newcommand{\bulletsep}{-3pt} % \itemsep inside rBullets
\newcommand{\jobskip}{0pt} % Extra space after each job's bullet list

%----------------------------------------------------------------------------------------
%	HEADINGS COMMANDS: Commands for printing name and address
%----------------------------------------------------------------------------------------

\def\name#1{\def\@name{#1}} % Defines the \name command to set name
\def\@name{} % Sets \@name to empty by default

% Address separator: a plain-text character, so ATS reads "a | b" and never a math glyph
\def\addressSep{\textbar}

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
    \def\\{\addressSep}% Spaces around \\ in the source surround the separator
    \centerline{#1}%
  \endgroup
  \par
  \addressskip
}

% \printname is used to print the name as a page header (plain text, not a PDF header)
\def\printname{%
  \begingroup
    \centerline{\namesize\bfseries\@name}%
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

% \resume@ifempty{text}{then}{else}: tests the argument without expanding it (safe for \href)
\newcommand{\resume@ifempty}[3]{\if\relax\detokenize{#1}\relax #2\else #3\fi}

% \rSep: separator between fields on one line
\newcommand{\rSep}{ \addressSep\ }

% \resume@field{value}{output}: prints output, preceded by \rSep unless it is the first non-empty field
\newif\ifresume@first
\newcommand{\resume@field}[2]{%
  \resume@ifempty{#1}{}{\ifresume@first\resume@firstfalse\else\rSep\fi#2}%
}

% \rJob{job title}{dates}{company}{location}{one-line description}; any argument may be empty.
% Prints one left-aligned line "Job Title | Company | Location | Dates" and the description below.
\newcommand{\rJob}[5]{%
  \resume@firsttrue
  \resume@field{#1}{\textbf{#1}}%
  \resume@field{#3}{#3}%
  \resume@field{#4}{#4}%
  \resume@field{#2}{#2}%
  \resume@ifempty{#5}{}{\\ \textit{#5}}%
}

% \rEntry{title}{organization}{dates}; any argument may be empty.
% Prints a bold title line and "Organization | Dates" below (education, certificates, awards, publications).
\newcommand{\rEntry}[3]{%
  \resume@ifempty{#1}{}{\textbf{#1}\resume@ifempty{#2#3}{}{\\}}%
  \resume@firsttrue
  \resume@field{#2}{#2}%
  \resume@field{#3}{#3}%
}

% Bullet list of achievements for a job (standard text bullet, extracts as U+2022)
\newenvironment{rBullets}{%
  \begin{itemize}
    \setlength{\itemsep}{\bulletsep}%
}{%
  \end{itemize}
  \vspace{\jobskip}%
}

% Legacy environment from the original template, kept for compatibility
\newenvironment{rSubsection}[4]{ % 4 input arguments - company name, year(s) employed, job title and location
 {\bfseries #1} \hfill {#2} % Bold company name and date on the right
 \ifthenelse{\equal{#3}{}}{}{ % If the third argument is not specified, don't print the job title and location line
  \\
  {\itshape #3} \hfill {\itshape #4} % Italic job title and location
  }\smallskip
  \begin{list}{\textbullet}{\leftmargin=0em} % Text bullet, no indentation
   \itemsep -0.5em \vspace{-0.5em} % Compress items in list together for aesthetics
  }{
  \end{list}
  \vspace{0.5em} % Some space after the list of bullet points
}
