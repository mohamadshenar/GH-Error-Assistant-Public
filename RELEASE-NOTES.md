# GH Error Assistant 3.4.0

For Rhino 9.1 or later in the Rhino 9 series on Windows with .NET 10. One package includes Grasshopper 1 and Grasshopper 2.

- **Locate in Rhino** selects and frames a verified referenced object while keeping existing selections. If the model, object or geometry changes, inspect again. Hidden, locked or ambiguous references can prevent navigation.
- **Data tree comparison** shows the first observed differences between fully sampled item ports, including GH2 Division layouts. Different paths or counts can be intentional. The comparison cannot prove which items the solver paired.
- **Input and output checks** include socket numbers, branch paths and zero-based item positions. GH1 now checks plane values and marks unsupported custom ports as uninspected.

Save your work. In Rhino Package Manager choose **gh-error-assistant 3.4.0** and restart Rhino. Select a component and choose **Error Assistant → Open Assistant**. Wait for the current solution before locating. Make repairs manually and use **Check Again**. Check the actual output even if the warning clears.

Coverage varies by editor and component. Sampling is bounded to 32 branches and 256 positions per port or less under time limits. Full dark appearance and 150% / 200% scaling remain unverified. No Rhino 8 distribution in this release. To roll back, remove 3.4.0 with Package Manager, install 3.3.0 and restart Rhino.
