"""Regression cases for padding detection at C# constructor-call boundaries."""
import unittest

from reaudit_chunks import scan_padding_methods


class PaddingScannerTests(unittest.TestCase):
    def test_delegating_constructor_calls_are_not_empty_methods(self):
        source = """
        class Glyph {
            public Glyph(Data data) : this(data, false) { }
            protected Glyph(Data data, bool small) { Initialize(data, small); }
        }
        class Small : Glyph {
            public Small(Data data) : base(data, true) { }
        }
        """
        self.assertEqual([], scan_padding_methods(source))

    def test_initializer_with_comments_and_line_breaks_is_a_call(self):
        source = """
        class Glyph {
            public Glyph(Data data) : /* actual initialization */
                this(data, false)
            {
            }
        }
        """
        self.assertEqual([], scan_padding_methods(source))

    def test_real_empty_methods_and_plain_constructors_remain_flagged(self):
        source = "class Glyph { public Glyph() { } public void Padding(int value) { } }"
        self.assertEqual({("Glyph", "empty_block"), ("Padding", "empty_block")},
                         {(hit['method'], hit['kind']) for hit in scan_padding_methods(source)})

    def test_escaped_keyword_method_is_not_a_constructor_initializer(self):
        source = "class Glyph { public void @this(int value) { } public void @base() { } }"
        self.assertEqual({'this', 'base'}, {hit['method'] for hit in scan_padding_methods(source)})

    def test_other_padding_checks_remain_active(self):
        source = """
        public readonly record struct DrawPlan(int Count);
        int Constant(int value) => 0;
        int Identity(int value) => value;
        DrawPlan PlanGlyphNative(int value) { return new DrawPlan(value); }
        """
        self.assertEqual({'constant_expr', 'identity_expr', 'plan_record_struct', 'plan_aggregator_method'},
                         {hit['kind'] for hit in scan_padding_methods(source)})

    def test_control_blocks_are_still_not_methods(self):
        source = "void Draw(bool ready) { if (ready) { } while (ready) { } }"
        self.assertEqual([], scan_padding_methods(source))


if __name__ == '__main__':
    unittest.main()
