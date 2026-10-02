# Compliance — contributor notes

## 7. Rules

- A new kind of sensitive text gets a classification in `Taxonomy`, an attribute, and a redactor mapping in
  `RedactorProvider` and `AddRedactors` together, with a test vector for the mask.
- A redactor must keep the output as long as the input unless it erases, and must not throw for any input.
