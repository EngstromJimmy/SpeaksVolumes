// Source text for the test PDFs. Each document has pages; each page has paragraphs.
// A "|" inside a word marks a forced hyphenated line break: "exem|pel" is printed as
// "exem-" at the end of one line and "pel" at the start of the next, and is expected
// back as "exempel" after cleaning.

export const documents = {
  english: {
    lang: 'en',
    title: 'Reader test document',
    header: 'Reader Test Document – A Short History of Reading',
    footer: (n, total) => `Page ${n} of ${total}`,
    pages: [
      [
        'Reading aloud is one of the oldest ways of sharing a text. Long before printed books were common, a single reader would stand before a group and read a letter, a law or a story to everyone who could not read it for themselves.',
        'Mr. Smith, a teacher in a small town, once said that a good reader makes the words feel like a conversa|tion rather than a lecture. Dr. Jones agreed, and added that the pace matters as much as the voice.',
        'In 1450 the printing press changed everything. By 1500 there were roughly 20,000,000 printed volumes in Europe, e.g. bibles, grammars and almanacs, and the habit of silent reading spread quickly.',
      ],
      [
        'Silent reading did not replace reading aloud, however. Families still gathered in the evening to hear a novel read chapter by chapter, and many authors wrote with that audience in mind.',
        'J. K. Rowling has said that she reads her drafts out loud to hear the rhythm of the sentences. The same advice appears in many writing guides, i.e. it is not new, and it works for letters, reports and speeches alike.',
        'Is it still useful today? Absolutely! Listening to a text helps people with dyslexia, people with poor eyesight and anyone who wants to rest their eyes after a long day at the screen.',
      ],
      [
        'Modern speech synthesis can read almost any document. The voice used here runs entirely in the browser, so the text never leaves the computer, which is an impor|tant property for private papers.',
        'The price of a good audiobook in the U.S. is about 14.99 dollars, while a synthetic voice costs nothing once it has been downloaded. The quality is not yet equal to a human narrator, but it improves every year.',
        'This is the last paragraph of the English test document. It ends here.',
      ],
    ],
  },
  swedish: {
    lang: 'sv',
    title: 'Testdokument för Reader',
    header: 'Testdokument för Reader – Om läsning på svenska',
    footer: (n, total) => `Sida ${n} av ${total}`,
    pages: [
      [
        'Högläsning är ett av de äldsta sätten att dela en text. Långt innan tryckta böcker blev vanliga läste en person högt för alla som inte själva kunde läsa, t.ex. ett brev, en lag eller en berättelse.',
        'Under 1800-talet blev läsning en vardaglig syssla i Sverige. Barnen lärde sig läsa i småskolan, och många familjer läste tillsammans på kvällarna, bl.a. ur Bibeln, almanackan och tidningarna.',
        'Det är ett bra exem|pel på hur läsning har förändrats över tid. Även i dag läser många föräldrar högt för sina barn före läggdags.',
      ],
      [
        'Ljudböcker har blivit mycket populära, d.v.s. allt fler väljer att lyssna i stället för att läsa. År 2025 lyssnade ungefär 1 000 000 svenskar på ljudböcker varje vecka.',
        'Fördelarna är många: man kan lyssna på bussen, i köket eller på en promenad. Det är också en hjälp för personer med dyslexi, nedsatt syn m.m. Kl. 14.30 varje fredag läser biblioteket högt för de äldsta.',
        'Är det svårt att få en dator att låta naturlig? Ja, men det går allt bättre! En s.k. neural röst låter i dag nästan som en männi|ska.',
      ],
      [
        'Den svenska rösten som används här heter nst och är den enda svenska rösten för Piper. Den laddas ned en gång, ca. 60 MB, och sparas sedan i webbläsaren.',
        'Åsa, Örjan och Ärlige Älg-Åke gick över ån för att hämta vatten. På vägen hem såg de en blåbärsbuske, en räv och en gammal kvarn.',
        'Detta är det sista stycket i det svenska testdokumentet. Det slutar här.',
      ],
    ],
  },
};
