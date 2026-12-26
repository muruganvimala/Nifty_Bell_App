# ML integration audit index

The original-project inspection and compatibility results are recorded in:

- [Original Python project audit](Original_ML_Project_Audit.md)
- [Feature and candle mapping](Feature_Mapping_Report.md)
- [Model compatibility](Model_Compatibility_Report.md)
- [Integration and verification report](ML_Integration_Report.md)
- [Prediction API contract](ML_Prediction_API.md)

The original Python tests ran before edits, and the final integration adds
only separate adapter modules, optional dependencies, and tests. Existing
user changes in the Python project were left untouched. No model or dataset
was retrained or overwritten.
