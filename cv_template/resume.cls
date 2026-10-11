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
%%%%%%%%%%%%%%%%%%%%%%%%%%%%%%%%%%%%%%%%%

\ProvidesClass{resume}[2026/10/10 v1.0 Resume class]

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

\usepackage{hyperref}
\hypersetup{
    colorlinks=true,
    linkcolor=blue,
    filecolor=magenta,
    urlcolor=blue,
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

\def\addressSep{$\diamond$} % Set default address separator to a diamond

% One, two or three address lines can be specified
\let\@addressone\relax
\let\@addresstwo\relax
\let\@addressthree\relax

% \address command can be used to set the first, second, and third address (last 2 optional)
\def\address#1{%
  \@ifundefined{@addresstwo}{%
    \def\@addresstwo{#1}%
  }{%
  \@ifundefined{@addressthree}{%
  \def\@addressthree{#1}%
  }{%
     \def\@addressone{#1}%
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

% Legacy environment from the original template, kept for compatibility
\newenvironment{rSubsection}[4]{ % 4 input arguments - company name, year(s) employed, job title and location
 {\bfseries #1} \hfill {#2} % Bold company name and date on the right
 \ifthenelse{\equal{#3}{}}{}{ % If the third argument is not specified, don't print the job title and location line
  \\
  {\itshape #3} \hfill {\itshape #4} % Italic job title and location
  }\smallskip
  \begin{list}{$\cdot$}{\leftmargin=0em} % \cdot used for bullets, no indentation
   \itemsep -0.5em \vspace{-0.5em} % Compress items in list together for aesthetics
  }{
  \end{list}
  \vspace{0.5em} % Some space after the list of bullet points
}
